using System.Runtime.InteropServices;

namespace Omnex.Host;

public sealed record AudioDevice(string Id, string Name, bool IsDefault);

public sealed record AudioSnapshot(float? Volume, bool? Muted, bool? MicrophoneMuted, AudioDevice[] Outputs, string? Error);

/// <summary>
/// Reads and controls Windows Core Audio endpoints. Speaker volume and mute use the
/// default render endpoint for the Multimedia role; microphone mute uses the default
/// capture endpoint for the Communications role. Every COM object is created per call
/// and released before the call returns, and all calls are serialized by one lock.
/// </summary>
/// <remarks>
/// SetOutput uses the undocumented IPolicyConfig interface (CPolicyConfigClient), the same
/// mechanism used by several open-source audio switchers. Microsoft does not document or
/// guarantee it; a future Windows build could change the vtable or remove it. If that
/// happens, the COM call fails and SetOutput throws rather than silently doing nothing.
/// Uses built-in .NET COM interop ([ComImport]); if the host is ever published trimmed,
/// BuiltInComInteropSupport must stay enabled.
/// </remarks>
public sealed class AudioService : IDisposable
{
    private readonly object _gate = new();
    private bool _disposed;

    public AudioSnapshot Read()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            float? volume = null;
            bool? muted = null;
            bool? micMuted = null;
            var outputs = Array.Empty<AudioDevice>();
            var errors = new List<string>();
            IMMDeviceEnumerator? enumerator = null;
            try
            {
                enumerator = CoreAudio.CreateEnumerator();
                string? defaultRenderId = null;

                IMMDevice? render = CoreAudio.GetDefault(enumerator, EDataFlow.eRender, ERole.eMultimedia);
                if (render is not null)
                {
                    try
                    {
                        defaultRenderId = CoreAudio.GetId(render);
                        CoreAudio.WithEndpointVolume(render, ev =>
                        {
                            ev.GetMasterVolumeLevelScalar(out float scalar);
                            ev.GetMute(out bool m);
                            volume = MathF.Round(Math.Clamp(scalar, 0f, 1f) * 100f, 1);
                            muted = m;
                        });
                    }
                    catch (Exception ex) { errors.Add("Output volume: " + ex.Message); }
                    finally { CoreAudio.Release(render); }
                }

                IMMDevice? capture = CoreAudio.GetDefault(enumerator, EDataFlow.eCapture, ERole.eCommunications);
                if (capture is not null)
                {
                    try
                    {
                        CoreAudio.WithEndpointVolume(capture, ev =>
                        {
                            ev.GetMute(out bool m);
                            micMuted = m;
                        });
                    }
                    catch (Exception ex) { errors.Add("Microphone: " + ex.Message); }
                    finally { CoreAudio.Release(capture); }
                }

                try
                {
                    outputs = CoreAudio.ListActiveRender(enumerator)
                        .Select(d => new AudioDevice(d.Id, d.Name, string.Equals(d.Id, defaultRenderId, StringComparison.OrdinalIgnoreCase)))
                        .ToArray();
                }
                catch (Exception ex) { errors.Add("Output list: " + ex.Message); }
            }
            catch (Exception ex)
            {
                errors.Add("Core Audio unavailable: " + ex.Message);
            }
            finally
            {
                CoreAudio.Release(enumerator);
            }
            return new AudioSnapshot(volume, muted, micMuted, outputs, errors.Count == 0 ? null : string.Join("; ", errors));
        }
    }

    /// <param name="percent">Master volume, 0..100 inclusive, finite.</param>
    public void SetVolume(float percent)
    {
        if (!float.IsFinite(percent) || percent < 0f || percent > 100f)
            throw new ArgumentOutOfRangeException(nameof(percent), percent, "Volume must be a finite value between 0 and 100.");
        float scalar = percent / 100f;
        WithDefaultEndpoint(EDataFlow.eRender, ERole.eMultimedia, "output", ev => ev.SetMasterVolumeLevelScalar(scalar, IntPtr.Zero));
    }

    public void SetMute(bool mute) =>
        WithDefaultEndpoint(EDataFlow.eRender, ERole.eMultimedia, "output", ev => ev.SetMute(mute, IntPtr.Zero));

    public void SetMicrophoneMute(bool mute) =>
        WithDefaultEndpoint(EDataFlow.eCapture, ERole.eCommunications, "microphone", ev => ev.SetMute(mute, IntPtr.Zero));

    /// <summary>
    /// Makes the given active render endpoint the default for the Console, Multimedia and
    /// Communications roles. On failure, roles already changed are restored to their
    /// previous defaults (best effort) and the original error is rethrown.
    /// </summary>
    public void SetOutput(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            throw new ArgumentException("Device id is required.", nameof(deviceId));

        lock (_gate)
        {
            ThrowIfDisposed();
            IMMDeviceEnumerator? enumerator = null;
            IPolicyConfig? policy = null;
            try
            {
                enumerator = CoreAudio.CreateEnumerator();
                var target = CoreAudio.ListActiveRender(enumerator)
                    .FirstOrDefault(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase));
                if (target is null)
                    throw new InvalidOperationException("The requested output device is not present or not an active playback endpoint.");

                ERole[] roles = [ERole.eConsole, ERole.eMultimedia, ERole.eCommunications];
                var previous = new Dictionary<ERole, string?>();
                foreach (var role in roles)
                {
                    IMMDevice? current = CoreAudio.GetDefault(enumerator, EDataFlow.eRender, role);
                    try { previous[role] = current is null ? null : CoreAudio.GetId(current); }
                    finally { CoreAudio.Release(current); }
                }

                policy = CoreAudio.CreatePolicyConfig();
                var changed = new List<ERole>();
                try
                {
                    foreach (var role in roles)
                    {
                        if (string.Equals(previous[role], target.Id, StringComparison.OrdinalIgnoreCase)) continue;
                        Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(target.Id, role));
                        changed.Add(role);
                    }
                }
                catch (Exception original)
                {
                    var rollbackErrors = new List<Exception>();
                    foreach (var role in changed)
                    {
                        string? prev = previous[role];
                        if (prev is null) continue;
                        try { Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(prev, role)); }
                        catch (Exception rex) { rollbackErrors.Add(rex); }
                    }
                    if (rollbackErrors.Count == 0) throw;
                    throw new AggregateException("Switching the output device failed and restoring the previous defaults also failed.",
                        rollbackErrors.Prepend(original));
                }
            }
            finally
            {
                CoreAudio.Release(policy);
                CoreAudio.Release(enumerator);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
    }

    private void WithDefaultEndpoint(EDataFlow flow, ERole role, string label, Action<IAudioEndpointVolume> action)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            IMMDeviceEnumerator? enumerator = null;
            IMMDevice? device = null;
            try
            {
                enumerator = CoreAudio.CreateEnumerator();
                device = CoreAudio.GetDefault(enumerator, flow, role)
                    ?? throw new InvalidOperationException($"No default {label} device is available.");
                CoreAudio.WithEndpointVolume(device, action);
            }
            finally
            {
                CoreAudio.Release(device);
                CoreAudio.Release(enumerator);
            }
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    // ---------------------------------------------------------------- interop

    private sealed record EndpointInfo(string Id, string Name);

    private static class CoreAudio
    {
        private const uint CLSCTX_ALL = 0x17;
        private const uint DEVICE_STATE_ACTIVE = 0x1;
        private const uint STGM_READ = 0x0;
        private const int E_NOTFOUND = unchecked((int)0x80070490);
        private const ushort VT_LPWSTR = 31;
        private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid ClsidPolicyConfigClient = new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
        private static readonly Guid IidAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");
        private static readonly PropertyKey PkeyDeviceFriendlyName = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);

        public static IMMDeviceEnumerator CreateEnumerator()
        {
            var type = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator, throwOnError: true)!;
            return (IMMDeviceEnumerator)Activator.CreateInstance(type)!;
        }

        public static IPolicyConfig CreatePolicyConfig()
        {
            var type = Type.GetTypeFromCLSID(ClsidPolicyConfigClient, throwOnError: true)!;
            object instance = Activator.CreateInstance(type)!;
            if (instance is IPolicyConfig policy) return policy;
            Release(instance);
            throw new PlatformNotSupportedException("IPolicyConfig is not available on this Windows build.");
        }

        /// <summary>Returns null when no endpoint exists for the role (E_NOTFOUND).</summary>
        public static IMMDevice? GetDefault(IMMDeviceEnumerator enumerator, EDataFlow flow, ERole role)
        {
            int hr = enumerator.GetDefaultAudioEndpoint(flow, role, out IMMDevice? device);
            if (hr == E_NOTFOUND) { Release(device); return null; }
            if (hr < 0) { Release(device); Marshal.ThrowExceptionForHR(hr); }
            return device;
        }

        public static string GetId(IMMDevice device)
        {
            device.GetId(out string id);
            return id;
        }

        public static void WithEndpointVolume(IMMDevice device, Action<IAudioEndpointVolume> action)
        {
            Guid iid = IidAudioEndpointVolume;
            device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object obj);
            try { action((IAudioEndpointVolume)obj); }
            finally { Release(obj); }
        }

        public static List<EndpointInfo> ListActiveRender(IMMDeviceEnumerator enumerator)
        {
            var result = new List<EndpointInfo>();
            enumerator.EnumAudioEndpoints(EDataFlow.eRender, DEVICE_STATE_ACTIVE, out IMMDeviceCollection collection);
            try
            {
                collection.GetCount(out uint count);
                for (uint i = 0; i < count; i++)
                {
                    collection.Item(i, out IMMDevice device);
                    try
                    {
                        string id = GetId(device);
                        result.Add(new EndpointInfo(id, GetFriendlyName(device) ?? id));
                    }
                    finally { Release(device); }
                }
            }
            finally { Release(collection); }
            return result;
        }

        private static string? GetFriendlyName(IMMDevice device)
        {
            IPropertyStore? store = null;
            try
            {
                device.OpenPropertyStore(STGM_READ, out store);
                var key = PkeyDeviceFriendlyName;
                var value = new PropVariant();
                store.GetValue(ref key, ref value);
                try
                {
                    if (value.vt == VT_LPWSTR && value.p != IntPtr.Zero)
                    {
                        string? name = Marshal.PtrToStringUni(value.p);
                        return string.IsNullOrWhiteSpace(name) ? null : name;
                    }
                    return null;
                }
                finally { PropVariantClear(ref value); }
            }
            catch (COMException)
            {
                return null;
            }
            finally { Release(store); }
        }

        public static void Release(object? com)
        {
            if (com is not null && Marshal.IsComObject(com))
            {
                try { Marshal.ReleaseComObject(com); } catch { /* never throw from cleanup */ }
            }
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant pvar);
    }

    private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }

    private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PropertyKey(Guid fmtid, uint pid)
    {
        public readonly Guid FmtId = fmtid;
        public readonly uint Pid = pid;
    }

    /// <summary>PROPVARIANT: 16 bytes on x86, 24 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort vt;
        public ushort wReserved1;
        public ushort wReserved2;
        public ushort wReserved3;
        public IntPtr p;
        public IntPtr p2;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice? ppEndpoint);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        void RegisterEndpointNotificationCallback(IntPtr pClient);
        void UnregisterEndpointNotificationCallback(IntPtr pClient);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        void GetCount(out uint pcDevices);
        void Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        void OpenPropertyStore(uint stgmAccess, out IPropertyStore ppProperties);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        void GetState(out uint pdwState);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint cProps);
        void GetAt(uint iProp, out PropertyKey pkey);
        void GetValue(ref PropertyKey key, ref PropVariant pv);
        void SetValue(ref PropertyKey key, ref PropVariant propvar);
        void Commit();
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr pNotify);
        void UnregisterControlChangeNotify(IntPtr pNotify);
        void GetChannelCount(out uint pnChannelCount);
        void SetMasterVolumeLevel(float fLevelDB, IntPtr pguidEventContext);
        void SetMasterVolumeLevelScalar(float fLevel, IntPtr pguidEventContext);
        void GetMasterVolumeLevel(out float pfLevelDB);
        void GetMasterVolumeLevelScalar(out float pfLevel);
        void SetChannelVolumeLevel(uint nChannel, float fLevelDB, IntPtr pguidEventContext);
        void SetChannelVolumeLevelScalar(uint nChannel, float fLevel, IntPtr pguidEventContext);
        void GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        void GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, IntPtr pguidEventContext);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        void GetVolumeStepInfo(out uint pnStep, out uint pnStepCount);
        void VolumeStepUp(IntPtr pguidEventContext);
        void VolumeStepDown(IntPtr pguidEventContext);
        void QueryHardwareSupport(out uint pdwHardwareSupportMask);
        void GetVolumeRange(out float pflVolumeMindB, out float pflVolumeMaxdB, out float pflVolumeIncrementdB);
    }

    /// <summary>
    /// Undocumented IPolicyConfig (Windows 7 and later layout, IID F8679F50-...).
    /// Vtable order must match exactly; only SetDefaultEndpoint is called.
    /// </summary>
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int bDefault, IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr pEndpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int bVisible);
    }
}

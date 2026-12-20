using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Omnex.Host;

public sealed record InstalledApplication(string Id,string Name,string Kind,string Target,string? IconPath);

/// <summary>Installed application index: shell AppsFolder + Start Menu shortcuts + user-added portable EXEs. Discovery never launches anything.</summary>
public sealed class ApplicationCatalog : IDisposable
{
    public const string StoreKind="store", DesktopKind="desktop", ShortcutKind="shortcut", PortableKind="portable";
    private const int MaxEntries=1024, MaxShortcutFiles=4000, MaxAppsFolderItems=4096, IconSize=64;
    private static readonly CompareInfo Turkish=CultureInfo.GetCultureInfo("tr-TR").CompareInfo;
    private static readonly StringComparer NameOrder=StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"),true);
    private static readonly Guid BhidEnumItems=new("94f60519-2850-4924-aa5a-d15e84868039"), BhidPropertyStore=new("0384e1a4-1523-439c-a4c8-ab911052f586");
    private static readonly PropertyKey PkeyAumid=new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),5), PkeyLinkTarget=new(new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"),2);
    private readonly string iconFolder, indexPath;
    private readonly object gate=new();
    private readonly SemaphoreSlim refreshLock=new(1,1);
    private readonly CancellationTokenSource lifetime=new();
    private volatile IReadOnlyList<InstalledApplication> items=Array.Empty<InstalledApplication>();
    private volatile bool disposed;
    private bool appsFolderComplete;
    public string? Warning { get; private set; }

    private sealed record Candidate(string Name,string Kind,string Target,string? Aumid,string? TargetPath,string Args,string IconSource);
    private sealed record CatalogFile(int Version,InstalledApplication[] Items);

    public ApplicationCatalog(string dataFolder) {
        var root=Path.GetFullPath(dataFolder); iconFolder=Path.Combine(root,"icons"); indexPath=Path.Combine(root,"catalog.json");
        Directory.CreateDirectory(iconFolder);
        try { items=Load(); } catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException) { items=Array.Empty<InstalledApplication>(); }
    }

    public IReadOnlyList<InstalledApplication> Items=>items;

    public InstalledApplication? Find(string id)=>string.IsNullOrEmpty(id)?null:items.FirstOrDefault(i=>string.Equals(i.Id,id,StringComparison.Ordinal));

    public string? IconFile(string id) {
        if(!IsValidId(id)) return null;
        var file=Path.Combine(iconFolder,id+".png"); return File.Exists(file)?file:null;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken=default) {
        ObjectDisposedException.ThrowIf(disposed,this);
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken,lifetime.Token);
        var token=linked.Token;
        await refreshLock.WaitAsync(token).ConfigureAwait(false);
        try {
            // WaitAsync returns immediately on cancellation; the STA worker stops at its next per-item check.
            var discovered=await RunSta(()=>Discover(token)).WaitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            lock(gate) { Commit(items.Where(i=>i.Kind==PortableKind),discovered.Concat(appsFolderComplete?[]:items.Where(i=>i.Kind is StoreKind or DesktopKind))); }
            Warning=appsFolderComplete?null:"Windows uygulama listesi kısmen okunabildi; önceki uygulamalar korundu.";
            if(appsFolderComplete) PruneIcons();
        } finally { refreshLock.Release(); }
    }

    public InstalledApplication AddPortable(string path) {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Dosya seçilmedi.",nameof(path));
        string full; try { full=Path.GetFullPath(path.Trim()); } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { throw new ArgumentException("Dosya yolu geçersiz.",nameof(path),ex); }
        if(!IsExistingExe(full)) throw new ArgumentException("Seçilen dosya mevcut bir .exe uygulaması değil.",nameof(path));
        var name=PortableName(full); var id=ComputeId(PortableKind,full);
        var icon=RunSta(()=>EnsureIcon(id,new Candidate(name,PortableKind,full,null,full,"",full))).GetAwaiter().GetResult();
        var app=new InstalledApplication(id,name,PortableKind,full,icon);
        lock(gate) { Commit(items.Where(i=>i.Kind==PortableKind&&i.Id!=id).Prepend(app),items.Where(i=>i.Kind!=PortableKind)); }
        return app;
    }

    public void Launch(string id) {
        ObjectDisposedException.ThrowIf(disposed,this);
        var app=Find(id) ?? throw new InvalidOperationException("Uygulama katalogda bulunamadı.");
        var unavailable=new InvalidOperationException($"“{app.Name}” artık kullanılamıyor.");
        switch(app.Kind) {
            case StoreKind or DesktopKind:
                if(!ValidAumid(app.Target)||!RunSta(()=>AppsItemExists(app.Target)).GetAwaiter().GetResult()) throw unavailable;
                var shell=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")) { UseShellExecute=false };
                shell.ArgumentList.Add("shell:AppsFolder\\"+app.Target);
                Process.Start(shell)?.Dispose(); break;
            case ShortcutKind:
                if(!File.Exists(app.Target)||RunSta(()=>ReadShortcut(app.Target)).GetAwaiter().GetResult() is null) throw unavailable;
                Process.Start(new ProcessStartInfo(app.Target) { UseShellExecute=true })?.Dispose(); break; // shell resolves .lnk incl. arguments/working dir
            case PortableKind:
                if(!IsExistingExe(app.Target)) throw unavailable;
                Process.Start(new ProcessStartInfo(app.Target) { UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(app.Target)! })?.Dispose(); break;
            default: throw unavailable;
        }
    }

    public bool CanLaunch(string id) {
        var app=Find(id); if(app is null)return false;
        try { return app.Kind switch {
            StoreKind or DesktopKind=>RunSta(()=>AppsItemExists(app.Target)).GetAwaiter().GetResult(),
            ShortcutKind=>File.Exists(app.Target)&&RunSta(()=>ReadShortcut(app.Target)).GetAwaiter().GetResult() is not null,
            PortableKind=>IsExistingExe(app.Target), _=>false
        }; } catch(Exception ex) when(Soft(ex)) {return false;}
    }

    public void Dispose() { if(disposed) return; disposed=true; lifetime.Cancel(); }

    internal static string KindLabel(string kind)=>kind switch {
        StoreKind=>"Microsoft Store uygulaması", DesktopKind=>"Masaüstü uygulaması", ShortcutKind=>"Başlat menüsü kısayolu", PortableKind=>"Taşınabilir uygulama", _=>"Uygulama" };

    // ---------- index ----------
    private void Commit(IEnumerable<InstalledApplication> portable,IEnumerable<InstalledApplication> others) {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var list=portable.Concat(others).Where(i=>seen.Add(i.Id)).Take(MaxEntries).OrderBy(i=>i.Name,NameOrder).ToArray();
        items=Array.AsReadOnly(list); Save(list);
    }

    private IReadOnlyList<InstalledApplication> Load() {
        if(!File.Exists(indexPath)) return Array.Empty<InstalledApplication>();
        var file=JsonSerializer.Deserialize<CatalogFile>(File.ReadAllText(indexPath));
        if(file?.Items is null) return Array.Empty<InstalledApplication>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        return Array.AsReadOnly(file.Items.Where(i=>i is not null&&!string.IsNullOrWhiteSpace(i.Name)&&i.Name.Length<=260&&!string.IsNullOrWhiteSpace(i.Target)&&i.Target.Length<=2048
                && i.Kind is StoreKind or DesktopKind or ShortcutKind or PortableKind&&TryComputeId(i.Kind,i.Target)==i.Id&&seen.Add(i.Id))
            .Take(MaxEntries).Select(i=>i with { Name=i.Name.Trim(),IconPath=IconFile(i.Id) }).ToArray());
    }

    private void Save(InstalledApplication[] list) {
        var temp=indexPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(temp,JsonSerializer.Serialize(new CatalogFile(1,list.Select(i=>i with { IconPath=null }).ToArray())),new UTF8Encoding(false));
            File.Move(temp,indexPath,true);
        } finally { TryDelete(temp); }
    }

    private void PruneIcons() {
        var keep=items.Select(i=>i.Id+".png").ToHashSet(StringComparer.OrdinalIgnoreCase);
        try {
            foreach(var file in Directory.EnumerateFiles(iconFolder)) {
                var name=Path.GetFileName(file);
                if(name.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase)) { if(File.GetLastWriteTimeUtc(file)<DateTime.UtcNow.AddMinutes(-10)) TryDelete(file); }
                else if(!keep.Contains(name)) TryDelete(file);
            }
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static bool IsValidId(string? id)=>id is { Length: 32 }&&id.All(c=>c is >='0' and <='9' or >='a' and <='f');

    private static string ComputeId(string kind,string target)=>TryComputeId(kind,target) ?? throw new ArgumentException("Uygulama hedefi geçersiz.");

    private static string? TryComputeId(string kind,string target) {
        string type, normalized;
        try {
            if(kind is StoreKind or DesktopKind) { type="appsfolder"; normalized=target.Trim().ToLowerInvariant(); }
            else { type=kind; normalized=Path.GetFullPath(target).ToLowerInvariant(); }
        } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(type+"\n"+normalized)),0,16).ToLowerInvariant();
    }

    // ---------- discovery (dedicated STA thread) ----------
    private static Task<T> RunSta<T>(Func<T> work) {
        var tcs=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            try { tcs.TrySetResult(work()); }
            catch (OperationCanceledException ex) { tcs.TrySetCanceled(ex.CancellationToken); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        }) { IsBackground=true,Name="Omnex uygulama kataloğu" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return tcs.Task;
    }

    private List<InstalledApplication> Discover(CancellationToken token) {
        var apps=new List<Candidate>();
        appsFolderComplete=false;
        try { appsFolderComplete=EnumerateAppsFolder(apps,token); } catch (Exception ex) when (Soft(ex)) { } // Keep previous shell IDs when this source is temporarily unavailable.
        var links=new List<Candidate>();
        foreach(var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) }.Where(Directory.Exists)) {
            var options=new EnumerationOptions { RecurseSubdirectories=true,IgnoreInaccessible=true,MaxRecursionDepth=8,AttributesToSkip=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint };
            foreach(var lnk in Directory.EnumerateFiles(root,"*.lnk",options).Take(MaxShortcutFiles)) {
                token.ThrowIfCancellationRequested();
                if(ReadShortcut(lnk) is { } c) links.Add(c);
            }
        }
        var output=new List<InstalledApplication>();
        foreach(var c in Merge(apps,links)) {
            token.ThrowIfCancellationRequested();
            if(TryComputeId(c.Kind,c.Target) is not { } id) continue;
            output.Add(new InstalledApplication(id,c.Name,c.Kind,c.Target,EnsureIcon(id,c)));
            if(output.Count>=MaxEntries) break;
        }
        return output;
    }

    private static List<Candidate> Merge(List<Candidate> apps,List<Candidate> links) {
        var result=new List<Candidate>(apps); var exact=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var s in links) {
            if(!exact.Add(s.TargetPath+"\n"+s.Args)) continue; // identical target + arguments
            if(s.Aumid is not null&&result.Any(a=>a.Kind!=ShortcutKind&&string.Equals(a.Aumid,s.Aumid,StringComparison.OrdinalIgnoreCase))) continue; // same shell identity
            var byPath=result.FirstOrDefault(a=>a.Kind!=ShortcutKind&&a.TargetPath is not null&&string.Equals(a.TargetPath,s.TargetPath,StringComparison.OrdinalIgnoreCase));
            if(byPath is not null && s.Args.Length==0) continue; // Argument variants supplement, never remove, the plain app identity.
            result.Add(s);
        }
        return result;
    }

    private static bool EnumerateAppsFolder(List<Candidate> apps,CancellationToken token) {
        if(!TryCreateItem("shell:AppsFolder",out var folder)) return false;
        bool complete=true;
        object? enumerator=null;
        try {
            var bhid=BhidEnumItems; var iid=typeof(IEnumShellItems).GUID;
            folder.BindToHandler(IntPtr.Zero,ref bhid,ref iid,out enumerator);
            var items=(IEnumShellItems)enumerator;
            for(var count=0;count<MaxAppsFolderItems;count++) {
                token.ThrowIfCancellationRequested();
                if(items.Next(1,out var child,out var fetched)!=0||fetched==0||child is null) break;
                try { if(ReadAppsItem(child) is { } c) apps.Add(c); } catch (Exception ex) when (Soft(ex)) { complete=false; }
                finally { Marshal.ReleaseComObject(child); }
            }
        } finally { if(enumerator is not null) Marshal.ReleaseComObject(enumerator); Marshal.ReleaseComObject(folder); }
        return complete;
    }

    private static Candidate? ReadAppsItem(IShellItem child) {
        const uint folderFlag=0x20000000;
        if(child.GetAttributes(folderFlag,out var attributes)>=0&&(attributes&folderFlag)!=0) return null;
        var name=DisplayName(child,0)?.Trim(); var aumid=DisplayName(child,0x80018001);
        if(string.IsNullOrWhiteSpace(name)||aumid is null||!ValidAumid(aumid)) return null;
        var pathLike=aumid.Contains('\\')||aumid.Contains(':');
        string? target=null;
        if(pathLike&&(target=ResolveAppsPath(aumid)) is null) return null; // URLs and unresolvable paths
        if(ReadItemProperty(child,PkeyLinkTarget) is { Length: >0 } linkTarget) target=Environment.ExpandEnvironmentVariables(linkTarget);
        if(target is not null&&!IsExistingExe(target)) return null; // documents, websites, folders
        if(IsUninstall(name,target,"")) return null;
        var kind=!pathLike&&aumid.Contains('!')?StoreKind:DesktopKind;
        return new Candidate(name,kind,aumid,pathLike?null:aumid,target is null?null:Path.GetFullPath(target),"","shell:AppsFolder\\"+aumid);
    }

    private static Candidate? ReadShortcut(string lnk) {
        object? link=null;
        try {
            link=new ShellLinkObject();
            ((IPersistFile)link).Load(lnk,0);
            var shell=(IShellLinkW)link; var buffer=new StringBuilder(2048);
            shell.GetPath(buffer,buffer.Capacity,IntPtr.Zero,0); var target=Environment.ExpandEnvironmentVariables(buffer.ToString().Trim());
            buffer.Clear(); shell.GetArguments(buffer,buffer.Capacity); var args=buffer.ToString().Trim();
            var name=ShellName(lnk) ?? Path.GetFileNameWithoutExtension(lnk);
            if(!IsExistingExe(target)||IsUninstall(name,target,args)) return null;
            var aumid=ReadProperty((IPropertyStore)link,PkeyAumid);
            return new Candidate(name,ShortcutKind,Path.GetFullPath(lnk),string.IsNullOrWhiteSpace(aumid)?null:aumid,Path.GetFullPath(target),args,lnk);
        } catch (Exception ex) when (Soft(ex)) { return null; }
        finally { if(link is not null) Marshal.FinalReleaseComObject(link); }
    }

    private static bool AppsItemExists(string aumid) {
        if(!TryCreateItem("shell:AppsFolder\\"+aumid,out var item)) return false;
        Marshal.ReleaseComObject(item); return true;
    }

    private static string? ShellName(string path) {
        if(!TryCreateItem(path,out var item)) return null;
        try { return DisplayName(item,0)?.Trim() is { Length: >0 } n?n:null; } finally { Marshal.ReleaseComObject(item); }
    }

    private static bool ValidAumid(string value)=>value.Length is >0 and <=1024&&!value.Any(c=>char.IsControl(c)||c=='"');

    private static bool IsExistingExe(string? path)=>!string.IsNullOrWhiteSpace(path)&&Path.IsPathFullyQualified(path)&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(path);

    private static bool IsUninstall(string name,string? target,string args) {
        bool Has(string text,string word)=>Turkish.IndexOf(text,word,CompareOptions.IgnoreCase)>=0;
        if(Has(name,"uninstall")||Has(name,"kaldır")||Has(name,"unins")) return true;
        var file=target is null?"":Path.GetFileName(target);
        return file.StartsWith("unins",StringComparison.OrdinalIgnoreCase)||file.Equals("msiexec.exe",StringComparison.OrdinalIgnoreCase)||Has(args,"/uninstall")||Has(args,"--uninstall");
    }

    private static string? ResolveAppsPath(string aumid) {
        if(aumid.Length>38&&aumid[0]=='{'&&aumid[37]=='}'&&Guid.TryParse(aumid.AsSpan(0,38),out var folder)) {
            var hr=SHGetKnownFolderPath(ref folder,0,IntPtr.Zero,out var raw);
            try { return hr==0&&Marshal.PtrToStringUni(raw) is { } root?Path.Join(root,aumid[38..].TrimStart('\\')):null; }
            finally { if(raw!=IntPtr.Zero) Marshal.FreeCoTaskMem(raw); }
        }
        return Path.IsPathFullyQualified(aumid)?aumid:null;
    }

    private static string PortableName(string path) {
        try {
            var info=FileVersionInfo.GetVersionInfo(path);
            var name=new[] { info.FileDescription,info.ProductName }.FirstOrDefault(n=>!string.IsNullOrWhiteSpace(n))?.Trim();
            if(name is not null) return name.Length>80?name[..80]:name;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return Path.GetFileNameWithoutExtension(path);
    }

    // ---------- icons ----------
    private string? EnsureIcon(string id,Candidate c) {
        var file=Path.Combine(iconFolder,id+".png");
        try {
            using var image=ShellImage(c.IconSource) ?? AssociatedIcon(c.TargetPath ?? c.Target);
            if(image is null) return null; // no real icon available: omit rather than fabricate
            var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try { image.Save(temp,ImageFormat.Png); File.Move(temp,file,true); } finally { TryDelete(temp); }
            return file;
        } catch (Exception ex) when (Soft(ex)||ex is ExternalException) { return null; }
    }

    private static Bitmap? ShellImage(string parsingName) {
        if(!TryCreateItem(parsingName,out var item)) return null;
        var bitmap=IntPtr.Zero;
        try { return ((IShellItemImageFactory)item).GetImage(new NativeSize(IconSize,IconSize),0x4,out bitmap)>=0&&bitmap!=IntPtr.Zero?FromHbitmap(bitmap):null; }
        catch (Exception ex) when (Soft(ex)) { return null; }
        finally { if(bitmap!=IntPtr.Zero) DeleteObject(bitmap); Marshal.ReleaseComObject(item); }
    }

    private static Bitmap? AssociatedIcon(string path) {
        if(!File.Exists(path)) return null;
        using var icon=Icon.ExtractAssociatedIcon(path); return icon?.ToBitmap();
    }

    private static Bitmap? FromHbitmap(IntPtr handle) {
        if(GetObject(handle,Marshal.SizeOf<NativeBitmap>(),out var info)==0) return null;
        int width=info.Width, height=Math.Abs(info.Height);
        if(width is <=0 or >512||height is <=0 or >512) return null;
        var header=new BitmapInfo { Size=40,Width=width,Height=-height,Planes=1,BitCount=32 }; // top-down 32bpp
        var pixels=new byte[width*height*4]; var dc=GetDC(IntPtr.Zero);
        try { if(GetDIBits(dc,handle,0,(uint)height,pixels,ref header,0)==0) return null; } finally { ReleaseDC(IntPtr.Zero,dc); }
        var hasAlpha=false; for(var i=3;i<pixels.Length;i+=4) if(pixels[i]!=0) { hasAlpha=true; break; }
        if(!hasAlpha) for(var i=3;i<pixels.Length;i+=4) pixels[i]=255;
        var bitmap=new Bitmap(width,height,hasAlpha?PixelFormat.Format32bppPArgb:PixelFormat.Format32bppArgb);
        var data=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,bitmap.PixelFormat);
        try { for(var y=0;y<height;y++) Marshal.Copy(pixels,y*width*4,data.Scan0+y*data.Stride,width*4); } finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    // ---------- interop helpers ----------
    private static bool Soft(Exception ex)=>ex is COMException or InvalidCastException or InvalidComObjectException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static bool TryCreateItem(string parsingName,out IShellItem item) {
        var iid=typeof(IShellItem).GUID; item=null!;
        if(SHCreateItemFromParsingName(parsingName,IntPtr.Zero,ref iid,out var created)<0||created is null) return false;
        item=created; return true;
    }

    private static string? DisplayName(IShellItem item,uint sigdn) {
        IntPtr raw=IntPtr.Zero;
        try { item.GetDisplayName(sigdn,out raw); return Marshal.PtrToStringUni(raw); }
        catch (Exception ex) when (Soft(ex)) { return null; }
        finally { if(raw!=IntPtr.Zero) Marshal.FreeCoTaskMem(raw); }
    }

    private static string? ReadItemProperty(IShellItem item,PropertyKey key) {
        object? store=null;
        try { var bhid=BhidPropertyStore; var iid=typeof(IPropertyStore).GUID; item.BindToHandler(IntPtr.Zero,ref bhid,ref iid,out store); return ReadProperty((IPropertyStore)store,key); }
        catch (Exception ex) when (Soft(ex)) { return null; }
        finally { if(store is not null) Marshal.ReleaseComObject(store); }
    }

    private static string? ReadProperty(IPropertyStore store,PropertyKey key) {
        var value=default(PropVariant);
        try { store.GetValue(ref key,out value); return value.Type==31&&value.Pointer!=IntPtr.Zero?Marshal.PtrToStringUni(value.Pointer):null; }
        catch (Exception ex) when (Soft(ex)) { return null; }
        finally { PropVariantClear(ref value); }
    }

    private static void TryDelete(string path) { try { if(File.Exists(path)) File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    [StructLayout(LayoutKind.Sequential)] private readonly record struct PropertyKey(Guid FormatId,uint PropertyId);
    [StructLayout(LayoutKind.Sequential)] private struct PropVariant { public ushort Type; public ushort Reserved1,Reserved2,Reserved3; public IntPtr Pointer; public IntPtr Pointer2; }
    [StructLayout(LayoutKind.Sequential)] private readonly record struct NativeSize(int Width,int Height);
    [StructLayout(LayoutKind.Sequential)] private struct NativeBitmap { public int Type,Width,Height,WidthBytes; public ushort Planes,BitsPixel; public IntPtr Bits; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo { public uint Size; public int Width,Height; public ushort Planes,BitCount; public uint Compression,SizeImage; public int XPelsPerMeter,YPelsPerMeter; public uint ClrUsed,ClrImportant,Color0,Color1,Color2,Color3; }

    [ComImport,Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem {
        void BindToHandler(IntPtr bindContext,[In] ref Guid handler,[In] ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out object result);
        void GetParent([MarshalAs(UnmanagedType.Interface)] out IShellItem parent);
        void GetDisplayName(uint sigdn,out IntPtr name);
        [PreserveSig] int GetAttributes(uint mask,out uint attributes);
        void Compare([MarshalAs(UnmanagedType.Interface)] IShellItem other,uint hint,out int order);
    }
    [ComImport,Guid("70629033-e363-4a28-a567-0db78006e6d7"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems { [PreserveSig] int Next(uint count,[MarshalAs(UnmanagedType.Interface)] out IShellItem? item,out uint fetched); }
    [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { [PreserveSig] int GetImage(NativeSize size,uint flags,out IntPtr bitmap); }
    [ComImport,Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore { void GetCount(out uint count); void GetAt(uint index,out PropertyKey key); void GetValue(ref PropertyKey key,out PropVariant value); }
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW {
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder file,int length,IntPtr findData,uint flags);
        void GetIDList(out IntPtr list); void SetIDList(IntPtr list);
        void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int length); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir,int length); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder args,int length);
    }
    [ComImport,Guid("00021401-0000-0000-C000-000000000046")] private class ShellLinkObject { }

    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path,IntPtr bindContext,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IShellItem? item);
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    [DllImport("gdi32.dll",EntryPoint="GetObjectW")] private static extern int GetObject(IntPtr handle,int size,out NativeBitmap bitmap);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc,IntPtr bitmap,uint start,uint lines,[Out] byte[] bits,ref BitmapInfo info,uint usage);
    [DllImport("gdi32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window,IntPtr dc);
}

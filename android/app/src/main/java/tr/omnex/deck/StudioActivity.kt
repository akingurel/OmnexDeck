package tr.omnex.deck

import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.view.Gravity
import android.view.KeyEvent
import android.view.View
import android.view.WindowManager
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import org.json.JSONObject
import java.util.UUID
import java.util.concurrent.Executors
import java.util.concurrent.RejectedExecutionException
import java.util.concurrent.ScheduledFuture
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicLong

/**
 * Omnex Deck Studio deck. Owns its polling and connection UI.
 *
 * Threads: [pollWorker] (status + workspace sync), [commandWorker] (exactly one command or save at a time) and
 * [assetWorker] (catalog + cache file writes). Icons use their own worker inside [StudioIconCache]. Every worker
 * result is posted to the main thread and dropped when the activity was destroyed or the epoch moved on.
 *
 * Declared internal because it implements the internal [StudioHost]; Kotlin internal classes are public JVM classes,
 * so the framework can still instantiate it from the manifest.
 */
internal class StudioActivity : Activity(), StudioHost {
    private val main = Handler(Looper.getMainLooper())
    private val pollWorker = Executors.newSingleThreadScheduledExecutor()
    private val commandWorker = Executors.newSingleThreadExecutor()
    private val assetWorker = Executors.newSingleThreadExecutor()
    private val spotifyWorker = Executors.newSingleThreadExecutor()
    private val imageWorker = Executors.newFixedThreadPool(2)
    override val icons = StudioIconCache(main)
    override val activity: Activity get() = this

    private var api: Api? = null
    private lateinit var cache: StudioCache
    private lateinit var selection: StudioSelection
    @Volatile private var active = false
    private var destroyed = false
    private val pollEpoch = AtomicInteger()
    private val commandEpoch = AtomicInteger()
    private val inflight = AtomicBoolean(false)
    private val forceWorkspace = AtomicBoolean(true)
    private val knownRevision = AtomicLong(-1)
    @Volatile private var rejectedRevision = -1L
    private var polling: ScheduledFuture<*>? = null

    // Main-thread state.
    private var workspace: StudioWorkspace? = null
    private var workspaceFromCache = false
    private var workspaceNote: String? = null
    private var status: StudioStatus? = null
    private var connected = false
    private var telemetryFresh = false
    private var sampledAtElapsed = 0L
    private var lastPollOk = 0L
    private var issue = LinkIssue.WAITING
    private var reason = "Bağlantı bekleniyor…"
    private var catalog = StudioCatalog.EMPTY
    private var catalogAttemptAt = -1L
    private var lastFailure: CommandFailure? = null
    private val cleanupWait = CleanupWait()
    private var lastWaitSeconds = 0
    private var profileId = ""
    private var pageId = ""
    private var editMode = false
    private val autoPage = AutoPageState()
    private val pageFrame by lazy { FrameLayout(this).apply { visibility = View.GONE } }
    private var deckRoot: View? = null
    private var appPage: AppPage? = null
    private var systemBarsShown = false
    private val tileFeedback = HashMap<String, Pair<TileFeedback, Long>>()
    private val deferred = ArrayList<() -> Unit>()
    private val openSheets = ArrayList<DeckSheet>()
    private val liveSheets = ArrayList<StudioLive>()
    private var flashText: String? = null
    private var flashColor = Color.WHITE
    private var flashUntil = 0L

    // Views.
    private lateinit var style: DeckStyle
    private lateinit var grid: StudioGrid
    private lateinit var cpuMeter: Meter
    private lateinit var gpuMeter: Meter
    private lateinit var ramMeter: Meter
    private lateinit var broom: View
    private lateinit var usbChip: View
    private lateinit var usbGlyph: StudioGlyph
    private lateinit var usbText: TextView
    private lateinit var profileText: TextView
    private lateinit var pageText: TextView
    private lateinit var statusText: TextView
    private lateinit var prevButton: View
    private lateinit var nextButton: View
    private lateinit var editText: TextView
    private lateinit var editChip: View
    private val tileViews = LinkedHashMap<String, StudioTileView>()
    private val ghostViews = ArrayList<StudioTileView>()

    private class Meter(val cell: View, val value: TextView)
    private class CommandSpec(val label: String, val path: String, val body: JSONObject, val tileId: String?, val memory: Boolean)

    private val watchdog = object : Runnable {
        override fun run() {
            if (!active || destroyed) return
            val now = SystemClock.elapsedRealtime()
            var changed = false
            // Live data is cleared after 10 s even while a long command occupies the command worker.
            if (connected && now - lastPollOk > 10_000) markOffline("Bilgisayar 10 saniyedir yanıt vermiyor; yeniden deneniyor.", LinkIssue.TIMEOUT)
            if (connected && telemetryFresh && now - sampledAtElapsed > 10_000) { telemetryFresh = false; changed = true }
            val wait = cleanupWait.secondsRemaining(now)
            if (wait != lastWaitSeconds) { lastWaitSeconds = wait; changed = true }
            if (changed) render()
            main.postDelayed(this, 1000)
        }
    }
    private val flashExpire = Runnable { flashText = null; updateFooter() }
    private val feedbackExpire = Runnable { updateTiles() }

    // --- Lifecycle -------------------------------------------------------------------------------------------

    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        window.addFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN)
        window.statusBarColor = DeckColors.background
        window.navigationBarColor = DeckColors.background
        val preferences = getSharedPreferences("connection", MODE_PRIVATE)
        val client = try {
            val token = preferences.getString("token", "") ?: ""
            if (token.isNotEmpty()) Api(preferences.getString("address", "") ?: "", preferences.getString("pin", "") ?: "", token) else null
        } catch (_: Exception) { null }
        if (client == null) { startActivity(Intent(this, MainActivity::class.java)); finish(); return }
        api = client
        icons.api = client
        cache = StudioCache(this, client.hostKey)
        selection = StudioSelection(getSharedPreferences("studio_ui", MODE_PRIVATE), client.hostKey)
        profileId = selection.profileId; pageId = selection.pageId
        style = DeckStyle(this)
        buildLayout()
        // The cached, previously validated workspace is shown immediately (commands stay disabled until connected).
        cache.load()?.let { workspace = it; workspaceFromCache = true; knownRevision.set(it.revision) }
        resolveSelection()
        rebuildGrid()
        render()
    }

    override fun onResume() {
        super.onResume()
        if (api == null) return
        active = true
        forceWorkspace.set(true)
        icons.resetFailures()
        startPolling()
        main.removeCallbacks(watchdog); main.post(watchdog)
        // Results of commands that were already dispatched before the pause are shown now; nothing is re-sent.
        val pending = deferred.toList(); deferred.clear(); pending.forEach { it() }
        appPage?.onShow()
        render()
    }

    override fun onPause() {
        active = false
        appPage?.onHide()
        pollEpoch.incrementAndGet(); commandEpoch.incrementAndGet()
        polling?.cancel(false); polling = null
        main.removeCallbacks(watchdog)
        if (api != null) {
            connected = false; status = null; telemetryFresh = false
            issue = LinkIssue.WAITING; reason = "Uygulama ön plana gelince yeniden bağlanır."
            render()
        }
        super.onPause()
    }

    override fun onDestroy() {
        destroyed = true
        active = false
        appPage?.onHide()
        closeSheets()
        main.removeCallbacksAndMessages(null)
        pollWorker.shutdownNow(); commandWorker.shutdownNow(); assetWorker.shutdownNow(); spotifyWorker.shutdownNow(); imageWorker.shutdownNow()
        icons.close()
        tileViews.clear(); ghostViews.clear()
        super.onDestroy()
    }

    @Suppress("DEPRECATION")
    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) hideSystemBars()
    }

    @Suppress("DEPRECATION")
    private fun hideSystemBars() {
        window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or View.SYSTEM_UI_FLAG_FULLSCREEN or View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
    }
    override fun restoreImmersive() { if (systemBarsShown && hasWindowFocus()) hideSystemBars() }

    override fun onKeyUp(keyCode: Int, event: KeyEvent): Boolean = when (keyCode) {
        KeyEvent.KEYCODE_PAGE_DOWN, KeyEvent.KEYCODE_RIGHT_BRACKET -> { changePage(1); true }
        KeyEvent.KEYCODE_PAGE_UP, KeyEvent.KEYCODE_LEFT_BRACKET -> { changePage(-1); true }
        KeyEvent.KEYCODE_E -> if (event.isCtrlPressed) { toggleEdit(); true } else super.onKeyUp(keyCode, event)
        else -> super.onKeyUp(keyCode, event)
    }

    // --- Layout ----------------------------------------------------------------------------------------------

    private fun dp(value: Int) = style.dp(value)

    private fun buildLayout() {
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; setBackgroundColor(DeckColors.background); setPadding(dp(6), 0, dp(6), dp(2))
        }
        val rail = LinearLayout(this).apply { gravity = Gravity.CENTER_VERTICAL }
        rail.addView(DeckLogo(this).apply { importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO }, LinearLayout.LayoutParams(dp(100), dp(48)))
        cpuMeter = meter(rail, "cpu", "CPU", 1.15f) { openSensors(0) }
        gpuMeter = meter(rail, "gpu", "GPU", 1.15f) { openSensors(1) }
        ramMeter = meter(rail, "ram", "RAM", 0.9f) { openMemory() }
        broom = FrameLayout(this).apply {
            isClickable = true; isFocusable = true; contentDescription = "RAM'i temizle"
            background = style.pressable(StudioPalette.panel, null, 12)
            addView(StudioGlyph(this@StudioActivity, "broom", Color.WHITE), FrameLayout.LayoutParams(dp(26), dp(26), Gravity.CENTER))
            setOnClickListener { cleanMemory() }
        }
        rail.addView(broom, LinearLayout.LayoutParams(dp(48), dp(44)).apply { leftMargin = dp(4) })
        usbGlyph = StudioGlyph(this, "usb", DeckColors.coral)
        usbText = style.text("USB", 12f, DeckColors.coral, bold = true, maxLines = 1, fixed = true)
        usbChip = LinearLayout(this).apply {
            gravity = Gravity.CENTER; isClickable = true; isFocusable = true
            background = style.pressable(StudioPalette.panel, null, 12)
            addView(usbGlyph, LinearLayout.LayoutParams(dp(18), dp(18)))
            addView(usbText, LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { leftMargin = dp(4) })
            setOnClickListener { openUsb() }
        }
        rail.addView(usbChip, LinearLayout.LayoutParams(dp(72), dp(44)).apply { leftMargin = dp(4) })
        root.addView(rail, LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(48)))

        grid = StudioGrid(this).apply { setPadding(0, dp(3), 0, dp(3)); onSwipe = { changePage(it) } }
        root.addView(grid, LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f))

        val footer = LinearLayout(this).apply { gravity = Gravity.CENTER_VERTICAL }
        profileText = style.text("Profil", 14f, Color.WHITE, bold = true, maxLines = 1, fixed = true)
        val profileChip = LinearLayout(this).apply {
            gravity = Gravity.CENTER_VERTICAL; isClickable = true; isFocusable = true; contentDescription = "Profil ve sayfa seç"
            background = style.pressable(StudioPalette.panel, null, 12); setPadding(dp(10), 0, dp(8), 0)
            addView(StudioGlyph(this@StudioActivity, "layers", DeckColors.mint), LinearLayout.LayoutParams(dp(18), dp(18)))
            addView(profileText, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { leftMargin = dp(8) })
            addView(StudioGlyph(this@StudioActivity, "chevronDown", DeckColors.muted), LinearLayout.LayoutParams(dp(14), dp(14)))
            setOnClickListener { openProfiles() }
        }
        footer.addView(profileChip, LinearLayout.LayoutParams(dp(150), dp(44)))
        prevButton = glyphButton("chevronLeft", "Önceki sayfa") { changePage(-1) }
        footer.addView(prevButton, LinearLayout.LayoutParams(dp(48), dp(48)).apply { leftMargin = dp(2) })
        pageText = style.text("—", 13f, Color.WHITE, bold = true, maxLines = 1, fixed = true).apply { gravity = Gravity.CENTER }
        statusText = style.text("", 11f, DeckColors.muted, maxLines = 1, fixed = true).apply { gravity = Gravity.CENTER }
        val center = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER; isClickable = true; isFocusable = true
            background = style.pressable(Color.TRANSPARENT, null, 12)
            addView(pageText, LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT))
            addView(statusText, LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT))
            setOnClickListener { if (!connected || workspaceNote != null) openUsb() else openProfiles() }
        }
        footer.addView(center, LinearLayout.LayoutParams(0, dp(48), 1f))
        nextButton = glyphButton("chevronRight", "Sonraki sayfa") { changePage(1) }
        footer.addView(nextButton, LinearLayout.LayoutParams(dp(48), dp(48)))
        val audio = glyphButton("speaker", "Ses ve medya") { openAudio() }.apply { background = style.pressable(StudioPalette.panel, null, 12) }
        footer.addView(audio, LinearLayout.LayoutParams(dp(52), dp(44)).apply { leftMargin = dp(4) })
        editText = style.text("Düzenle", 14f, Color.WHITE, bold = true, maxLines = 1, fixed = true)
        editChip = LinearLayout(this).apply {
            gravity = Gravity.CENTER; isClickable = true; isFocusable = true
            background = style.pressable(StudioPalette.panel, null, 12)
            addView(StudioGlyph(this@StudioActivity, "edit", Color.WHITE), LinearLayout.LayoutParams(dp(18), dp(18)))
            addView(editText, LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { leftMargin = dp(6) })
            setOnClickListener { toggleEdit() }
        }
        footer.addView(editChip, LinearLayout.LayoutParams(dp(104), dp(44)).apply { leftMargin = dp(4) })
        root.addView(footer, LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(48)))
        // The deck and an integrated app page share one window, so pages inherit immersive mode (no Dialog).
        deckRoot = root
        @Suppress("DEPRECATION")
        window.decorView.setOnSystemUiVisibilityChangeListener { systemBarsShown = it and View.SYSTEM_UI_FLAG_HIDE_NAVIGATION == 0 }
        setContentView(FrameLayout(this).apply {
            addView(root, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT))
            addView(pageFrame, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT))
        })
    }

    private fun meter(rail: LinearLayout, icon: String, title: String, weight: Float, onClick: () -> Unit): Meter {
        val cell = LinearLayout(this).apply {
            gravity = Gravity.CENTER_VERTICAL; isClickable = true; isFocusable = true
            background = style.pressable(Color.TRANSPARENT, null, 12); setPadding(dp(6), 0, dp(4), 0)
            setOnClickListener { onClick() }
        }
        cell.addView(StudioGlyph(this, icon, DeckColors.mint), LinearLayout.LayoutParams(dp(20), dp(20)))
        val texts = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        texts.addView(style.text(title, 10f, DeckColors.muted, bold = true, maxLines = 1, fixed = true))
        val value = style.text("—", 14f, Color.WHITE, bold = true, maxLines = 1, fixed = true)
        texts.addView(value)
        cell.addView(texts, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { leftMargin = dp(6) })
        rail.addView(cell, LinearLayout.LayoutParams(0, dp(48), weight))
        return Meter(cell, value)
    }

    private fun glyphButton(kind: String, description: String, onClick: () -> Unit): FrameLayout = FrameLayout(this).apply {
        contentDescription = description; isClickable = true; isFocusable = true
        background = style.pressable(Color.TRANSPARENT, null, 12)
        addView(StudioGlyph(this@StudioActivity, kind, Color.WHITE), FrameLayout.LayoutParams(dp(20), dp(20), Gravity.CENTER))
        setOnClickListener { onClick() }
    }

    // --- Selection and grid ----------------------------------------------------------------------------------

    private fun currentProfile(): StudioProfile? = workspace?.profile(profileId)
    private fun currentPage(): StudioPage? = currentProfile()?.pages?.firstOrNull { it.id == pageId }

    /** Keeps the phone-local profile/page when it still exists, otherwise falls back to the host default. */
    private fun resolveSelection() {
        val ws = workspace ?: return
        val profile = ws.profile(profileId) ?: ws.profile(ws.selectedProfileId) ?: ws.profiles.firstOrNull() ?: return
        val page = profile.pages.firstOrNull { it.id == pageId } ?: profile.pages.firstOrNull() ?: return
        if (profile.id != profileId || page.id != pageId) {
            profileId = profile.id; pageId = page.id
            selection.profileId = profileId; selection.pageId = pageId
        }
    }

    private fun rebuildGrid() {
        grid.removeAllViews(); tileViews.clear(); ghostViews.clear()
        val page = currentPage()
        if (page == null) {
            val message = style.text(if (workspace == null) "Profil yükleniyor…\nUSB bağlantısı kurulunca Windows'taki deste görünür." else "Bu profilde sayfa yok.",
                15f, DeckColors.muted).apply { gravity = Gravity.CENTER }
            grid.addView(message, StudioGrid.Cell(0, 0, StudioRules.COLUMNS, StudioRules.ROWS))
        } else {
            page.tiles.forEach { tile ->
                val view = StudioTileView(this, icons).apply {
                    this.tile = tile
                    setOnClickListener { onTileTap(tile.id) }
                    setOnLongClickListener { openEditorFor(tile.id); true }
                }
                grid.addView(view, StudioGrid.Cell(tile.column, tile.row, tile.width, tile.height))
                tileViews[tile.id] = view
            }
            for (row in 0 until StudioRules.ROWS) for (column in 0 until StudioRules.COLUMNS) {
                if (page.tiles.any { it.covers(column, row) }) continue
                val ghost = StudioTileView(this, icons).apply {
                    ghost = true
                    contentDescription = "Boş hücre, sütun ${column + 1}, satır ${row + 1}. Yeni tuş eklemek için dokun"
                    setOnClickListener { openNewTile(column, row) }
                }
                grid.addView(ghost, StudioGrid.Cell(column, row, 1, 1))
                ghostViews.add(ghost)
            }
        }
        updateTiles(); updateFooter()
    }

    private fun isMissing(tile: StudioTile): Boolean =
        tile.action.kind == "app" && catalog.loaded && catalog.byId[tile.action.target] == null

    private fun updateTiles() {
        val now = SystemClock.elapsedRealtime()
        var nextExpiry = Long.MAX_VALUE
        tileViews.forEach { (id, view) ->
            val tile = view.tile ?: return@forEach
            val entry = tileFeedback[id]
            val feedback = when {
                entry == null -> TileFeedback.NONE
                entry.first == TileFeedback.SENDING -> TileFeedback.SENDING
                entry.second > now -> { nextExpiry = minOf(nextExpiry, entry.second); entry.first }
                else -> { tileFeedback.remove(id); TileFeedback.NONE }
            }
            val missing = isMissing(tile)
            view.feedback = feedback
            view.editing = editMode
            view.unavailable = missing
            view.hasPage = panelOf(tile) != null && status?.spotify == true
            view.offline = !connected && tile.action.kind != "none" && !missing && !editMode
            view.caption = StudioText.describe(tile.action, catalog)
            val stateText = when {
                editMode -> "düzenlemek için dokun"
                tile.action.kind == "none" -> "atanmadı, düzenlemek için dokun"
                missing -> "uygulama bulunamadı, düzenlemek için dokun"
                feedback == TileFeedback.SENDING -> "gönderiliyor"
                !connected -> "USB bekleniyor"
                else -> "hazır; uzun bas: düzenle"
            }
            view.contentDescription = "${tile.label}. ${StudioText.kindName(tile.action.kind)}: ${StudioText.describe(tile.action, catalog)}. $stateText"
        }
        ghostViews.forEach { it.editing = editMode }
        main.removeCallbacks(feedbackExpire)
        if (nextExpiry != Long.MAX_VALUE) main.postDelayed(feedbackExpire, (nextExpiry - now).coerceAtLeast(50))
    }

    private fun changePage(delta: Int) {
        val profile = currentProfile() ?: return
        val index = profile.pages.indexOfFirst { it.id == pageId }
        val target = index + delta
        if (target !in profile.pages.indices) { flash(if (delta > 0) "Son sayfa" else "İlk sayfa", DeckColors.muted, 1200); return }
        selectPage(profile.id, profile.pages[target].id)
    }

    override fun selectPage(profileId: String, pageId: String) {
        val ws = workspace ?: return
        val profile = ws.profile(profileId) ?: return
        if (profile.pages.none { it.id == pageId }) return
        this.profileId = profileId; this.pageId = pageId
        selection.profileId = profileId; selection.pageId = pageId
        rebuildGrid()
    }

    private fun toggleEdit() {
        editMode = !editMode
        if (editMode) flash("Düzenleme modu · bir tuşa veya boş hücreye dokun. Boyut ve sıra: Windows Studio", DeckColors.mint, 4500)
        else flash("Düzenleme bitti", DeckColors.muted, 1500)
        render()
    }

    // --- Rendering -------------------------------------------------------------------------------------------

    private fun render() {
        if (destroyed || !::grid.isInitialized) return
        appPage?.refresh(state())
        updateRail(); updateFooter(); updateTiles(); refreshLive()
    }

    private fun updateRail() {
        val st = status.takeIf { connected && telemetryFresh }
        if (st == null) {
            cpuMeter.value.text = "—"; gpuMeter.value.text = "—"; ramMeter.value.text = "—"
            val why = if (!connected) issue.brief else "veri eski"
            cpuMeter.cell.contentDescription = "CPU: $why. Ayrıntı için dokun"
            gpuMeter.cell.contentDescription = "GPU: $why. Ayrıntı için dokun"
            ramMeter.cell.contentDescription = "RAM: $why. Ayrıntı için dokun"
        } else {
            val all = SensorMath.sensors(st.raw)
            fun temp(value: Double?) = value?.let { "${SensorMath.format(it)}°" } ?: "—°"
            val cpuLoad = SensorMath.cpuLoad(st.raw); val cpuTemp = SensorMath.primaryTemperature(all, "Cpu")
            val gpuLoad = SensorMath.gpuLoad(all); val gpuTemp = SensorMath.primaryTemperature(all, "Gpu")
            val ram = SensorMath.memoryLoad(st.raw)
            cpuMeter.value.text = "${SensorMath.format(cpuLoad)}% · ${temp(cpuTemp)}"
            gpuMeter.value.text = "${SensorMath.format(gpuLoad)}% · ${temp(gpuTemp)}"
            ramMeter.value.text = "${SensorMath.format(ram)}%"
            cpuMeter.cell.contentDescription = "CPU yükü ${SensorMath.format(cpuLoad)} yüzde, sıcaklık " + (cpuTemp?.let { "${SensorMath.format(it)} derece" } ?: "okunamıyor")
            gpuMeter.cell.contentDescription = "GPU yükü ${SensorMath.format(gpuLoad)} yüzde, sıcaklık " + (gpuTemp?.let { "${SensorMath.format(it)} derece" } ?: "okunamıyor")
            ramMeter.cell.contentDescription = "RAM kullanımı ${SensorMath.format(ram)} yüzde. Bellek ayrıntısı için dokun"
        }
        val wait = cleanupWait.secondsRemaining(SystemClock.elapsedRealtime())
        val canClean = active && connected && !inflight.get() && !editMode && wait == 0
        broom.isEnabled = canClean
        broom.alpha = if (canClean) 1f else 0.4f
        broom.contentDescription = when {
            wait > 0 -> "RAM temizliği için $wait saniye bekleyin"
            !connected -> "RAM'i temizle, USB bekleniyor"
            editMode -> "RAM'i temizle, düzenleme modunda kapalı"
            else -> "RAM'i temizle"
        }
        val color = when { connected && telemetryFresh -> DeckColors.mint; connected -> StudioPalette.amber; else -> DeckColors.coral }
        usbGlyph.ink = color; usbText.setTextColor(color)
        usbText.text = when { !active -> "Bekle"; connected -> "USB"; issue == LinkIssue.AUTH -> "Eşleş"; else -> "Yok" }
        usbChip.contentDescription = "USB bağlantısı: " + (if (connected) (if (telemetryFresh) "bağlı" else "bağlı, sensör verisi eski") else reason) + ". Ayrıntı için dokun"
    }

    private fun updateFooter() {
        if (!::statusText.isInitialized) return
        val profile = currentProfile(); val page = currentPage()
        profileText.text = profile?.name ?: "Profil"
        val pages = profile?.pages ?: emptyList()
        val index = pages.indexOfFirst { it.id == page?.id }
        pageText.text = if (page != null) "${page.name}  ·  ${index + 1}/${pages.size}" else "—"
        prevButton.isEnabled = index > 0; prevButton.alpha = if (index > 0) 1f else 0.3f
        nextButton.isEnabled = index in 0 until pages.size - 1; nextButton.alpha = if (nextButton.isEnabled) 1f else 0.3f
        editText.text = if (editMode) "Bitti" else "Düzenle"
        editChip.background = style.pressable(if (editMode) DeckColors.blue else StudioPalette.panel, if (editMode) DeckColors.mint else null, 12)
        editChip.contentDescription = if (editMode) "Düzenleme modundan çık" else "Düzenleme modu"
        val now = SystemClock.elapsedRealtime()
        val flash = flashText?.takeIf { now < flashUntil }
        val (text, color) = when {
            flash != null -> flash to flashColor
            !active -> "Duraklatıldı" to DeckColors.muted
            !connected -> "${issue.brief}${if (workspaceFromCache && workspace != null) " · önbellek" else ""} · ayrıntı için dokun" to DeckColors.coral
            workspaceNote != null -> "Profil uyarısı · ayrıntı için dokun" to StudioPalette.amber
            editMode -> "Düzenleme modu · tuşa dokun" to DeckColors.mint
            !telemetryFresh -> "Sensör verisi eski" to StudioPalette.amber
            else -> "Hazır · ${status?.computer?.ifBlank { "bilgisayar" } ?: "bilgisayar"}" to DeckColors.muted
        }
        statusText.text = text; statusText.setTextColor(color)
        (statusText.parent as? View)?.contentDescription = "${pageText.text}. $text"
    }

    private fun flash(text: String, color: Int, durationMs: Long = 3500) {
        flashText = text; flashColor = color; flashUntil = SystemClock.elapsedRealtime() + durationMs
        main.removeCallbacks(flashExpire); main.postDelayed(flashExpire, durationMs)
        updateFooter()
    }

    // --- Sheets ----------------------------------------------------------------------------------------------

    override fun present(sheet: DeckSheet, live: StudioLive?) {
        if (destroyed || isFinishing) return
        openSheets.add(sheet); if (live != null) liveSheets.add(live)
        sheet.onDismiss { openSheets.remove(sheet); if (live != null) liveSheets.remove(live) }
        sheet.show()
        live?.refresh(state())
    }

    private fun closeSheets() {
        val sheets = openSheets.toList(); openSheets.clear(); liveSheets.clear()
        sheets.forEach { it.dismiss() }
    }

    private fun refreshLive() {
        if (liveSheets.isEmpty()) return
        val snapshot = state()
        liveSheets.toList().forEach { it.refresh(snapshot) }
    }

    override fun state(): StudioState = StudioState(active, connected, issue, reason, status, telemetryFresh, sampledAtElapsed, inflight.get(), editMode,
        cleanupWait.secondsRemaining(SystemClock.elapsedRealtime()), workspace, workspaceFromCache, workspaceNote, catalog, lastFailure)

    private fun openSensors(tab: Int) { val sheet = StudioSensorsSheet(this, tab); present(sheet.sheet, sheet) }
    override fun openMemory() { val sheet = StudioMemorySheet(this); present(sheet.sheet, sheet) }
    private fun openAudio() { val sheet = StudioAudioSheet(this); present(sheet.sheet, sheet) }
    private fun openUsb() { val sheet = StudioUsbSheet(this); present(sheet.sheet, sheet) }
    private fun openProfiles() {
        if (workspace == null) { flash("Profil henüz yüklenmedi", DeckColors.muted); return }
        val sheet = StudioProfileSheet(this, profileId, pageId); present(sheet.sheet, sheet)
    }

    override fun openEditor(tileId: String) = openEditorFor(tileId)

    private fun openEditorFor(tileId: String) {
        val ws = workspace ?: run { flash("Profil henüz yüklenmedi", DeckColors.muted); return }
        val (profile, page, tile) = ws.locate(tileId) ?: run { flash("Bu tuş artık yok; profil güncellendi.", StudioPalette.amber); return }
        val editor = StudioQuickEditor(this, ws, profile, page, tile, isNew = false)
        present(editor.sheet, editor)
    }

    private fun openNewTile(column: Int, row: Int) {
        val ws = workspace ?: return
        val profile = currentProfile() ?: return
        val page = currentPage() ?: return
        if (page.tiles.size >= StudioRules.MAX_TILES) { flash("Bu sayfada en fazla 18 tuş olabilir", StudioPalette.amber); return }
        if (page.tiles.any { it.covers(column, row) }) return
        val tile = StudioTile(StudioWorkspace.newId(), "Yeni tuş", "auto", "blue", column, row, 1, 1, StudioAction())
        val editor = StudioQuickEditor(this, ws, profile, page, tile, isNew = true)
        present(editor.sheet, editor)
    }

    override fun repair() {
        // Stored credentials stay untouched; MainActivity replaces them only after a successful new pairing.
        startActivity(Intent(this, MainActivity::class.java).putExtra(MainActivity.EXTRA_REPAIR, true))
    }

    override fun retryNow() {
        if (!active) return
        polling?.cancel(false); polling = null
        pollEpoch.incrementAndGet()
        flash("Yeniden deneniyor…", DeckColors.muted, 1500)
        startPolling()
    }

    // --- Polling and workspace sync --------------------------------------------------------------------------

    private fun startPolling() {
        if (!active || polling != null) return
        val client = api ?: return
        val epoch = pollEpoch.get()
        polling = try { pollWorker.scheduleWithFixedDelay({ pollOnce(client, epoch) }, 0, 2, TimeUnit.SECONDS) } catch (_: RejectedExecutionException) { null }
    }

    /** Poll thread only. */
    private fun pollOnce(client: Api, epoch: Int) {
        if (!active || pollEpoch.get() != epoch) return
        try {
            val snapshot = StudioJson.parseStatus(JSONObject(client.request("/v2/status")))
            var fetched: StudioWorkspace? = null
            var note: String? = null
            val hostRevision = snapshot.workspaceRevision
            val known = knownRevision.get()
            val needed = forceWorkspace.get() ||
                (hostRevision != null && hostRevision != known && hostRevision != rejectedRevision) ||
                (hostRevision == null && known < 0)
            if (needed && active && pollEpoch.get() == epoch) {
                try {
                    fetched = fetchWorkspace(client)
                    rejectedRevision = -1L
                    forceWorkspace.set(false)
                } catch (ex: StudioFormatException) {
                    note = ex.message; rejectedRevision = hostRevision ?: -1L; forceWorkspace.set(false)
                } catch (ex: org.json.JSONException) {
                    note = "Profil yanıtı okunamadı; son geçerli profil kullanılıyor."; rejectedRevision = hostRevision ?: -1L; forceWorkspace.set(false)
                } catch (ex: ApiError) {
                    if (ex.status == 401 || ex.status == 403) throw ex
                    note = "Profil alınamadı: ${ex.message}"
                    if (ex.status == 404 || ex.status == 400) { rejectedRevision = hostRevision ?: -1L; forceWorkspace.set(false) }
                }
            }
            fetched?.let { storeCache(it) }
            val received = SystemClock.elapsedRealtime()
            main.post { if (active && !destroyed && pollEpoch.get() == epoch) applyPoll(snapshot, received, fetched, note, needed) }
        } catch (ex: Exception) {
            main.post { if (active && !destroyed && pollEpoch.get() == epoch) markOffline(StudioErrors.readable(ex), StudioErrors.classify(ex)) }
        }
    }

    /** Poll thread. Revision 0 without profiles imports the phone's legacy profiles exactly once (409: someone else did). */
    private fun fetchWorkspace(client: Api): StudioWorkspace {
        var document = StudioJson.parseWorkspace(JSONObject(client.request("/v2/workspace")))
        if (document.needsImport) {
            document = try {
                StudioJson.parseWorkspace(JSONObject(client.request("/v2/workspace/import", StudioLegacy.importBody(this), UUID.randomUUID().toString())))
            } catch (ex: ApiError) {
                if (!ex.conflict) throw ApiError(ex.status, "Eski telefon profilleri aktarılamadı: ${ex.message}", ex.conflict, ex.duplicate, ex.hostMessage)
                StudioJson.parseWorkspace(JSONObject(client.request("/v2/workspace")))
            }
            if (document.needsImport) throw StudioFormatException("Bilgisayar profilleri henüz hazırlamadı.")
        }
        knownRevision.set(document.revision)
        return document
    }

    private fun storeCache(document: StudioWorkspace) {
        try { assetWorker.execute { cache.store(document) } } catch (_: RejectedExecutionException) { }
    }

    private fun applyPoll(snapshot: StudioStatus, received: Long, fetched: StudioWorkspace?, note: String?, attempted: Boolean) {
        val wasConnected = connected
        connected = true
        status = snapshot
        lastPollOk = received
        issue = LinkIssue.NONE; reason = "Şifreli USB bağlantısı etkin."
        telemetryFresh = snapshot.ageSeconds in 0.0..10.0
        sampledAtElapsed = received - (snapshot.ageSeconds.coerceIn(0.0, 86_400.0) * 1000).toLong()
        if (fetched != null) { workspaceNote = null; applyWorkspace(fetched, fromHost = true) }
        else if (note != null) workspaceNote = note
        else if (attempted) workspaceNote = null
        if (!wasConnected) {
            icons.resetFailures()
        }
        followForeground(snapshot)
        // The host discovers applications asynchronously. An empty first response is not final.
        loadCatalog(false)
        render()
    }

    /** Opens the page mapped to the Windows app in front. Waits while the user is editing or a sheet is open. */
    private fun followForeground(snapshot: StudioStatus) {
        if (editMode || openSheets.isNotEmpty() || appPage != null) return
        val profile = currentProfile() ?: return
        val target = autoPage.onStatus(snapshot.autoPages, profile.pages.map { it.id }, pageId) ?: return
        val page = profile.pages.firstOrNull { it.id == target } ?: return
        selectPage(profile.id, page.id)
        flash("Otomatik · ${page.name}", DeckColors.mint, 1500)
    }

    private fun applyWorkspace(document: StudioWorkspace, fromHost: Boolean) {
        workspace = document
        workspaceFromCache = !fromHost
        knownRevision.set(document.revision)
        resolveSelection()
        rebuildGrid()
    }

    private fun markOffline(why: String, kind: LinkIssue) {
        connected = false; status = null; telemetryFresh = false
        issue = kind; reason = why
        render()
    }

    override fun reloadWorkspace() {
        forceWorkspace.set(true)
        flash("Güncel profil isteniyor…", DeckColors.muted, 2000)
    }

    override fun loadCatalog(force: Boolean) {
        if (catalog.loading) return
        val now = SystemClock.elapsedRealtime()
        val missingBindings = workspace?.profiles?.any { profile -> profile.pages.any { page -> page.tiles.any { isMissing(it) } } } == true
        val ready = catalog.loaded && catalog.items.isNotEmpty() && catalog.error == null && !missingBindings
        if (!force && !CatalogRefreshPolicy.shouldRefresh(connected, catalog.loading, ready, catalogAttemptAt, now)) return
        val client = api ?: return
        if (!connected) { if (!catalog.loaded) { catalog = StudioCatalog(catalog.items, false, false, null); refreshLive() }; return }
        catalogAttemptAt = now
        catalog = StudioCatalog(catalog.items, catalog.loaded, true, null)
        refreshLive()
        try {
            assetWorker.execute {
                val result: Result<List<StudioApp>> = try { Result.success(StudioJson.parseCatalog(JSONObject(client.request("/v2/catalog")))) } catch (ex: Exception) { Result.failure(ex) }
                main.post {
                    if (destroyed) return@post
                    val items = result.getOrNull()
                    catalog = if (items != null) { StudioCatalog(items, true, false, null) }
                    else StudioCatalog(catalog.items, catalog.loaded, false, StudioErrors.readable(result.exceptionOrNull() ?: Exception()))
                    updateTiles(); refreshLive()
                }
            }
        } catch (_: RejectedExecutionException) { catalog = StudioCatalog(catalog.items, catalog.loaded, false, null) }
    }

    // --- Commands --------------------------------------------------------------------------------------------

    private fun onTileTap(tileId: String) {
        val tile = currentPage()?.tiles?.firstOrNull { it.id == tileId } ?: return
        if (editMode || tile.action.kind == "none" || isMissing(tile)) { openEditorFor(tileId); return }
        // An app with a phone page opens that page; if the app is closed on the PC it is started once as well.
        val panel = panelOf(tile)
        if (panel == "spotify" && connected && status?.spotify == true) {
            if (status?.spotifyRunning != true) runCommand(CommandSpec(tile.label, "/v2/execute/${tile.id}", JSONObject(), tile.id, false), null)
            openAppPage(panel); return
        }
        runCommand(CommandSpec(tile.label, "/v2/execute/${tile.id}", JSONObject(), tile.id, tile.action.kind == "memoryClean"), null)
    }

    override fun cleanMemory() {
        runCommand(CommandSpec("RAM temizliği", "/v2/system/memoryClean", JSONObject(), null, true), null)
    }

    override fun fetch(path: String, done: (Result<JSONObject>) -> Unit) = fetchOn(spotifyWorker, path, done)
    override fun fetchImage(path: String, done: (Result<JSONObject>) -> Unit) = fetchOn(imageWorker, path, done)

    private fun fetchOn(worker: java.util.concurrent.ExecutorService, path: String, done: (Result<JSONObject>) -> Unit) {
        val client = api
        if (client == null || !connected || !active) { done(Result.failure(IllegalStateException("USB bağlı değil."))); return }
        try {
            worker.execute {
                val result = try { Result.success(JSONObject(client.request(path))) } catch (ex: Exception) { Result.failure(ex) }
                main.post { if (!destroyed) done(result) }
            }
        } catch (_: RejectedExecutionException) { }
    }

    override fun command(path: String, body: JSONObject, label: String, done: (StudioOutcome) -> Unit): Boolean =
        runCommand(CommandSpec(label, path, body, null, false), done)

    override fun openAppPage(key: String) {
        if (destroyed) return
        if (appPage?.key == key) return
        appPage?.onHide()
        val page = AppPages.create(key, this) ?: return
        closeSheets()
        appPage = page
        pageFrame.removeAllViews(); pageFrame.addView(page.view, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT))
        pageFrame.visibility = View.VISIBLE; deckRoot?.visibility = View.INVISIBLE
        page.refresh(state())
        if (active) page.onShow()
    }

    override fun closeAppPage() {
        val page = appPage ?: return
        page.onHide(); appPage = null
        pageFrame.visibility = View.GONE; pageFrame.removeAllViews(); deckRoot?.visibility = View.VISIBLE
        render()
    }

    @Deprecated("Activity back handling on Android 7")
    @Suppress("DEPRECATION")
    override fun onBackPressed() {
        val page = appPage
        if (page != null) { if (!page.onBack()) closeAppPage(); return }
        super.onBackPressed()
    }

    private fun panelOf(tile: StudioTile): String? =
        if (tile.action.kind == "app") catalog.byId[tile.action.target]?.panel else null

    override fun system(action: String, body: JSONObject, label: String, done: (StudioOutcome) -> Unit): Boolean {
        val spec = CommandSpec(label, "/v2/system/$action", body, null, action == "memoryClean")
        return runCommand(spec, done)
    }

    /**
     * Dispatches at most one command. Rejected taps are reported and dropped: nothing is queued, nothing is sent
     * after a pause (epoch check on the worker), and a dispatched result is kept and shown after resume.
     */
    private fun runCommand(spec: CommandSpec, done: ((StudioOutcome) -> Unit)?): Boolean {
        val client = api ?: return false
        val now = SystemClock.elapsedRealtime()
        val rejection = when {
            !active -> "Uygulama arka planda · gönderilmedi"
            editMode -> "Düzenleme modunda komut gönderilmez · Bitti'ye bas"
            !connected -> "USB bağlı değil · komut gönderilmedi"
            spec.memory && cleanupWait.secondsRemaining(now) > 0 -> "RAM temizliği için ${cleanupWait.secondsRemaining(now)} sn bekleyin"
            inflight.get() -> "Önceki komut sürüyor · bu dokunuş gönderilmedi"
            else -> null
        }
        if (rejection != null || !inflight.compareAndSet(false, true)) {
            val message = rejection ?: "Önceki komut sürüyor · bu dokunuş gönderilmedi"
            flash(message, StudioPalette.amber, 2500)
            done?.invoke(StudioOutcome(StudioOutcomeKind.FAILED, message))
            return false
        }
        val epoch = commandEpoch.get()
        spec.tileId?.let { tileFeedback[it] = TileFeedback.SENDING to Long.MAX_VALUE }
        flash(if (spec.memory) "RAM temizleniyor… sonuç ölçülüyor" else "${spec.label} · gönderiliyor…", Color.WHITE, if (spec.memory) 60_000 else 15_000)
        render()
        try {
            commandWorker.execute {
                var sent = false
                var response: String? = null
                var failure: Exception? = null
                try {
                    if (commandEpoch.get() == epoch && active) {
                        sent = true
                        response = client.request(spec.path, spec.body, UUID.randomUUID().toString())
                    }
                } catch (ex: Exception) { failure = ex }
                val wasSent = sent; val body = response; val error = failure
                main.post {
                    inflight.set(false)
                    if (destroyed) return@post
                    if (active) finishCommand(spec, wasSent, body, error, done)
                    else {
                        spec.tileId?.let { tileFeedback.remove(it) }
                        deferred.add { finishCommand(spec, wasSent, body, error, done) }
                    }
                }
            }
        } catch (_: RejectedExecutionException) {
            inflight.set(false); spec.tileId?.let { tileFeedback.remove(it) }; render(); return false
        }
        return true
    }

    private fun finishCommand(spec: CommandSpec, sent: Boolean, response: String?, failure: Exception?, done: ((StudioOutcome) -> Unit)?) {
        val now = SystemClock.elapsedRealtime()
        val responseJson = try { response?.let { JSONObject(it) } } catch (_: Exception) { null }
        val hostSaysFailed = failure == null && responseJson?.opt("ok") == false
        val kind = when {
            !sent -> StudioOutcomeKind.FAILED
            hostSaysFailed -> StudioOutcomeKind.FAILED
            failure == null -> StudioOutcomeKind.SUCCESS
            failure is java.net.SocketTimeoutException -> StudioOutcomeKind.UNKNOWN
            failure is ApiError || failure is java.net.ConnectException || failure is javax.net.ssl.SSLException -> StudioOutcomeKind.FAILED
            else -> StudioOutcomeKind.UNKNOWN // the connection broke after the request may have reached the computer
        }
        val hostMessage = (responseJson?.opt("message") as? String)?.filter { !Character.isISOControl(it) }?.trim()?.take(80)?.ifBlank { null }
        val message = when (kind) {
            StudioOutcomeKind.SUCCESS -> "✓ ${spec.label}" + (hostMessage?.let { " · $it" } ?: "")
            StudioOutcomeKind.UNKNOWN -> "${spec.label}: sonuç bilinmiyor · otomatik tekrar yok"
            StudioOutcomeKind.FAILED -> when {
                !sent -> "${spec.label}: uygulama arka plana geçti, gönderilmedi"
                hostSaysFailed -> "${spec.label}: ${hostMessage ?: "bilgisayar komutu tamamlayamadı"}"
                else -> "${spec.label}: ${StudioErrors.readable(failure!!)}"
            }
        }
        if (kind != StudioOutcomeKind.SUCCESS) lastFailure = CommandFailure(spec.label, message, System.currentTimeMillis())
        spec.tileId?.let { id ->
            val shown = when (kind) { StudioOutcomeKind.SUCCESS -> TileFeedback.SUCCESS; StudioOutcomeKind.UNKNOWN -> TileFeedback.UNKNOWN; else -> TileFeedback.ERROR }
            tileFeedback[id] = shown to now + if (kind == StudioOutcomeKind.SUCCESS) 1600L else 4000L
        }
        flash(message, StudioUi.outcomeColor(kind), if (kind == StudioOutcomeKind.SUCCESS) 2500 else 5000)
        if (spec.memory) {
            if (sent && (failure == null || kind == StudioOutcomeKind.UNKNOWN || (failure is ApiError && failure.status in listOf(429, 500)))) cleanupWait.completed(now)
            val outcome = when {
                kind == StudioOutcomeKind.SUCCESS -> MemoryOutcome.parse(response)
                kind == StudioOutcomeKind.UNKNOWN -> MemoryOutcome.failed("Bilgisayar zamanında yanıt vermedi.", false, uncertain = true)
                else -> MemoryOutcome.failed(message.substringAfter(": "), failure is ApiError && failure.status == 429)
            }
            present(memoryResultSheet(this, outcome))
        }
        if (failure is ApiError && failure.status == 404 && spec.path.startsWith("/v2/execute/")) forceWorkspace.set(true)
        when {
            failure is ApiError && (failure.status == 401 || failure.status == 403) -> markOffline(failure.message ?: "Eşleştirme geçersiz.", LinkIssue.AUTH)
            failure != null && failure !is ApiError && kind == StudioOutcomeKind.FAILED -> markOffline(StudioErrors.readable(failure), StudioErrors.classify(failure))
        }
        done?.invoke(StudioOutcome(kind, message))
        render()
    }

    override fun saveWorkspace(base: StudioWorkspace, candidate: StudioWorkspace, done: (StudioSaveResult) -> Unit) {
        val client = api ?: return done(StudioSaveResult.Failed("Eşleştirme bulunamadı."))
        if (!active || !connected) { done(StudioSaveResult.Failed("USB bağlı değil. Taslak korunuyor; bağlantı gelince tekrar kaydet.")); return }
        val document = try { StudioJson.parseWorkspace(candidate.copy(revision = base.revision).toJson()) }
            catch (ex: StudioFormatException) { done(StudioSaveResult.Rejected(ex.message ?: "Profil geçersiz.")); return }
        if (!inflight.compareAndSet(false, true)) { done(StudioSaveResult.Failed("Bir komut sürüyor; bitince tekrar kaydet.")); return }
        val epoch = commandEpoch.get()
        render()
        try {
            commandWorker.execute {
                val result: StudioSaveResult = try {
                    if (commandEpoch.get() != epoch || !active) StudioSaveResult.Failed("Uygulama arka plana geçti; kaydedilmedi.")
                    else {
                        val body = JSONObject().put("expectedRevision", base.revision).put("document", document.toJson())
                        StudioSaveResult.Saved(StudioJson.parseWorkspace(JSONObject(client.request("/v2/workspace/save", body, UUID.randomUUID().toString()))))
                    }
                } catch (ex: ApiError) {
                    when {
                        ex.conflict -> StudioSaveResult.Conflict(ex.message ?: "Profil başka bir ekranda değişti.")
                        ex.status == 400 -> StudioSaveResult.Rejected(ex.message ?: "Bilgisayar profili geçersiz buldu.")
                        else -> StudioSaveResult.Failed(ex.message ?: "Kaydedilemedi.")
                    }
                } catch (_: java.net.SocketTimeoutException) {
                    StudioSaveResult.Failed("Kaydın sonucu bilinmiyor (zaman aşımı). Profil yenilenince kontrol et; otomatik tekrar yapılmadı.")
                } catch (_: StudioFormatException) {
                    StudioSaveResult.Failed("Bilgisayar yanıtı okunamadı; kaydın sonucu profil yenilenince görünür.")
                } catch (_: org.json.JSONException) {
                    StudioSaveResult.Failed("Bilgisayar yanıtı okunamadı; kaydın sonucu profil yenilenince görünür.")
                } catch (ex: Exception) {
                    StudioSaveResult.Failed(StudioErrors.readable(ex))
                }
                if (result is StudioSaveResult.Saved) storeCache(result.workspace)
                main.post {
                    inflight.set(false)
                    if (destroyed) return@post
                    when (result) {
                        is StudioSaveResult.Saved -> { applyWorkspace(result.workspace, fromHost = true); flash("✓ Kaydedildi · Windows ile eşit", DeckColors.mint, 2500) }
                        is StudioSaveResult.Rejected -> Unit
                        else -> forceWorkspace.set(true)
                    }
                    done(result)
                    render()
                }
            }
        } catch (_: RejectedExecutionException) {
            inflight.set(false); done(StudioSaveResult.Failed("Kaydedilemedi.")); render()
        }
    }
}

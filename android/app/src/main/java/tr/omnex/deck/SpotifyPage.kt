package tr.omnex.deck

import android.content.res.ColorStateList
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Color
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.text.TextUtils
import android.util.Base64
import android.util.LruCache
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.AbsListView
import android.widget.BaseAdapter
import android.widget.FrameLayout
import android.widget.HorizontalScrollView
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.SeekBar
import android.widget.TextView
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import org.json.JSONArray
import org.json.JSONObject

internal class SpotifyPlaylistItem(val id: String, val uri: String, val name: String, val total: Int, val image: String?)
internal class SpotifyTrackItem(val uri: String, val name: String, val artists: String, val album: String, val durationMs: Int, val image: String?)
internal class SpotifyResultItem(val uri: String, val kind: String, val name: String, val detail: String, val image: String?)
internal class SpotifyPlayerState(
    val available: Boolean, val isPlaying: Boolean, val title: String?, val artists: String?, val image: String?,
    val progressMs: Int, val durationMs: Int, val shuffle: Boolean, val repeat: String, val device: String?,
    val contextUri: String?, val trackUri: String?, val liked: Boolean?
)

/** Parsing of the host's fixed /v2/spotify responses. Values are bounded; nothing here reaches Spotify directly. */
internal object SpotifyJson {
    private val uri = Regex("^spotify:(track|playlist|album|artist):[A-Za-z0-9]{22}$")
    private val id = Regex("^[A-Za-z0-9]{22}$")
    private val key = Regex("^[0-9a-f]{32}$")
    fun validUri(value: String?) = value != null && uri.matches(value)
    private fun str(o: JSONObject, name: String, max: Int): String? = (o.opt(name) as? String)?.filter { !Character.isISOControl(it) }?.trim()?.take(max)?.ifBlank { null }
    private fun int(o: JSONObject, name: String): Int = (o.opt(name) as? Number)?.toInt()?.coerceIn(0, 86_400_000) ?: 0
    private fun image(o: JSONObject): String? = str(o, "image", 32)?.takeIf { key.matches(it) }
    private fun list(root: JSONObject): List<JSONObject> = (root.opt("items") as? JSONArray)?.let { a -> (0 until minOf(a.length(), 300)).mapNotNull { a.opt(it) as? JSONObject } } ?: emptyList()

    fun playlists(root: JSONObject): List<SpotifyPlaylistItem> = list(root).mapNotNull { o ->
        val i = str(o, "id", 22)?.takeIf { id.matches(it) } ?: return@mapNotNull null
        val u = str(o, "uri", 64)?.takeIf { validUri(it) } ?: return@mapNotNull null
        SpotifyPlaylistItem(i, u, str(o, "name", 80) ?: "Çalma listesi", int(o, "total"), image(o))
    }
    fun tracks(root: JSONObject): List<SpotifyTrackItem> = list(root).mapNotNull { o ->
        val u = str(o, "uri", 64)?.takeIf { validUri(it) && it.startsWith("spotify:track:") } ?: return@mapNotNull null
        SpotifyTrackItem(u, str(o, "name", 120) ?: "Şarkı", str(o, "artists", 120) ?: "", str(o, "album", 120) ?: "", int(o, "durationMs"), image(o))
    }
    fun results(root: JSONObject): List<SpotifyResultItem> = list(root).mapNotNull { o ->
        val u = str(o, "uri", 64)?.takeIf { validUri(it) } ?: return@mapNotNull null
        val kind = str(o, "kind", 8)?.takeIf { it == "track" || it == "album" || it == "artist" } ?: return@mapNotNull null
        if (!u.startsWith("spotify:$kind:")) return@mapNotNull null
        SpotifyResultItem(u, kind, str(o, "name", 120) ?: "", str(o, "detail", 120) ?: "", image(o))
    }
    fun player(o: JSONObject) = SpotifyPlayerState(
        o.opt("available") == true, o.opt("isPlaying") == true, str(o, "title", 120), str(o, "artists", 120), image(o),
        int(o, "progressMs"), int(o, "durationMs"), o.opt("shuffle") == true,
        str(o, "repeat", 8)?.takeIf { it == "track" || it == "context" } ?: "off", str(o, "device", 60),
        str(o, "contextUri", 64)?.takeIf { validUri(it) }, str(o, "trackUri", 64)?.takeIf { validUri(it) },
        when (o.opt("liked")) { true -> true; false -> false; else -> null })
    fun time(ms: Int): String { val s = ms / 1000; return "%d:%02d".format(s / 60, s % 60) }
}

/**
 * Spotify page (design: docs/spotify-page-design.md). Fixed player on the left, collection on the right.
 * All Spotify traffic goes through the PC; the player is polled every 4 s only while the page is visible and
 * progress advances locally in between.
 */
internal class SpotifyPage(private val host: StudioHost) : AppPage {
    override val key = "spotify"
    private val activity = host.activity
    private val style = DeckStyle(activity)
    private val main = Handler(Looper.getMainLooper())
    private var visible = false
    private var state: StudioState = host.state()

    /** [title] is the short tab label (all four fit 268 dp without scrolling); [longName] is used in messages. */
    private enum class Section(val title: String, val longName: String, val path: String, val needsScopes: Boolean) {
        PLAYLISTS("Listeler", "Çalma listeleri", "/v2/spotify/playlists", false),
        LIKED("Beğenilenler", "Beğenilen şarkılar", "/v2/spotify/liked", true),
        RECENT("Geçmiş", "Son çalınanlar", "/v2/spotify/recent", false),
        TOP("En çok", "En çok dinlediklerin", "/v2/spotify/top", true)
    }
    private sealed class Row {
        class Playlist(val item: SpotifyPlaylistItem) : Row()
        class Track(val item: SpotifyTrackItem, val contextUri: String?, val queued: Boolean = false) : Row()
        class Result(val item: SpotifyResultItem) : Row()
        object Skeleton : Row()
        class Message(val text: String, val color: Int, val action: String? = null, val onAction: (() -> Unit)? = null) : Row()
    }

    private var section = Section.PLAYLISTS
    private val loaded = HashMap<Section, Any>()        // List<SpotifyPlaylistItem> or List<SpotifyTrackItem>
    private val errors = HashMap<Section, String>()
    private val loading = HashSet<Section>()
    private var openList: SpotifyPlaylistItem? = null
    private var openTracks: List<SpotifyTrackItem>? = null
    private var openError: String? = null
    private var playlistScroll = 0 to 0
    /** Right-column mode besides the tabs: search results or the play queue. */
    private enum class Mode { BROWSE, SEARCH, QUEUE }
    private var mode = Mode.BROWSE
    private var searchQuery = ""
    private var searchResults: List<SpotifyResultItem>? = null
    private var searchError: String? = null
    private var searching = false
    private var queue: List<SpotifyTrackItem>? = null
    private var queueError: String? = null

    private var player: SpotifyPlayerState? = null
    private var playerAt = 0L
    private var seeking = false
    private var likeBusy = false
    private var flashUntil = 0L
    /** Mode the user just chose; Spotify reports it ~2 s later, so older polls must not flip the icon back. */
    private var pendingShuffle: Pair<Boolean, Long>? = null
    private var pendingRepeat: Pair<String, Long>? = null
    private val imageRetry = HashMap<String, Long>()

    // ---------- views ----------
    override val view: LinearLayout = style.vertical().apply {
        setBackgroundColor(DeckColors.background)
        isFocusableInTouchMode = true; descendantFocusability = ViewGroup.FOCUS_BEFORE_DESCENDANTS
    }
    private val deviceText = style.text("", 12f, DeckColors.muted, maxLines = 1, fixed = true).apply { gravity = Gravity.CENTER }
    private val cover = ImageView(activity).apply { scaleType = ImageView.ScaleType.CENTER_CROP; background = style.surface(Color.TRANSPARENT, 12); clipToOutline = true }
    private val title = style.text("", 17f, Color.WHITE, bold = true, maxLines = 2)
    private val artist = style.text("", 13f, DeckColors.muted, maxLines = 1)
    private val heart = StudioGlyph(activity, "heart", Color.WHITE)
    private val heartCell = FrameLayout(activity)
    private val openSpotify = style.button("Spotify'ı aç", Tone.PRIMARY) { launch() }
    private val seek = SeekBar(activity)
    private val elapsed = style.text("0:00", 12f, DeckColors.muted, maxLines = 1, fixed = true)
    private val length = style.text("0:00", 12f, DeckColors.muted, maxLines = 1, fixed = true).apply { gravity = Gravity.END }
    private val shuffleGlyph = StudioGlyph(activity, "shuffle", Color.WHITE)
    private val repeatGlyph = StudioGlyph(activity, "repeat", Color.WHITE)
    private val playGlyph = StudioGlyph(activity, "playOnly", Color.WHITE)
    private val shuffleCell = FrameLayout(activity)
    private val repeatCell = FrameLayout(activity)
    private val tabs = LinearLayout(activity).apply { gravity = Gravity.CENTER_VERTICAL }
    private val tabViews = HashMap<Section, Pair<TextView, View>>()
    private val tabScroll = HorizontalScrollView(activity).apply { isHorizontalScrollBarEnabled = false; isFillViewport = true; addView(tabs, FrameLayout.LayoutParams(MATCH, MATCH)) }
    private val listHeader = style.horizontal().apply { gravity = Gravity.CENTER_VERTICAL; visibility = View.GONE }
    private val listHeaderTitle = style.text("", 15f, Color.WHITE, bold = true, maxLines = 1)
    private val playAll = style.button("Tümünü çal", Tone.PRIMARY) { openList?.let { play(it.uri, null, it.name) } }
    private val searchBar = style.horizontal().apply { gravity = Gravity.CENTER_VERTICAL; visibility = View.GONE }
    private val searchField = style.field("Şarkı, albüm ya da sanatçı", 100).apply {
        setSingleLine(); imeOptions = EditorInfo.IME_ACTION_SEARCH; inputType = android.text.InputType.TYPE_CLASS_TEXT
        textSize = 14f; setPadding(style.dp(10), 0, style.dp(10), 0)
        // A hardware Enter arrives as IME_NULL with a key event.
        setOnEditorActionListener { _, action, event ->
            if (action == EditorInfo.IME_ACTION_SEARCH || action == EditorInfo.IME_NULL && event?.action == android.view.KeyEvent.ACTION_DOWN) { runSearch(); true } else false
        }
    }
    private val list = ListView(activity).apply {
        divider = null; dividerHeight = 0; selector = android.graphics.drawable.ColorDrawable(Color.TRANSPARENT)
        isVerticalScrollBarEnabled = false; cacheColorHint = Color.TRANSPARENT; overScrollMode = View.OVER_SCROLL_NEVER
    }
    private var rows: List<Row> = emptyList()
    private val adapter = RowAdapter()

    private val poll = object : Runnable { override fun run() { if (!visible) return; loadPlayer(); main.postDelayed(this, 4000) } }
    private val inputMethods get() = activity.getSystemService(android.content.Context.INPUT_METHOD_SERVICE) as InputMethodManager
    private val tick = object : Runnable {
        override fun run() {
            if (!visible) return
            renderProgress()
            // The keyboard brings the system bars back, also when it is dismissed with Back.
            if (!inputMethods.isFullscreenMode) host.restoreImmersive()
            main.postDelayed(this, 1000)
        }
    }

    init {
        // Header 48 dp: back · title · device · (nothing unsupported)
        val header = style.horizontal().apply { gravity = Gravity.CENTER_VERTICAL }
        header.addView(style.glyphButton("back", "Ana ekrana dön") { host.closeAppPage() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)))
        header.addView(StudioGlyph(activity, "music", DeckColors.mint), LinearLayout.LayoutParams(style.dp(22), style.dp(22)).apply { leftMargin = style.dp(2) })
        header.addView(style.text("Spotify", 17f, Color.WHITE, bold = true, maxLines = 1, fixed = true), LinearLayout.LayoutParams(WRAP, WRAP).apply { leftMargin = style.dp(10) })
        header.addView(deviceText, LinearLayout.LayoutParams(0, WRAP, 1f).apply { leftMargin = style.dp(12); rightMargin = style.dp(8) })
        header.addView(iconCell(FrameLayout(activity), StudioGlyph(activity, "search", Color.WHITE), "Ara") { openSearch() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)))
        header.addView(iconCell(FrameLayout(activity), StudioGlyph(activity, "queue", Color.WHITE), "Sıradaki") { openQueue() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)).apply { leftMargin = style.dp(4) })
        view.addView(header, LinearLayout.LayoutParams(MATCH, style.dp(48)).apply { leftMargin = style.dp(4); rightMargin = style.dp(12) })

        val body = style.horizontal()
        body.addView(buildPlayer(), LinearLayout.LayoutParams(style.dp(264), MATCH))
        body.addView(buildCollection(), LinearLayout.LayoutParams(0, MATCH, 1f).apply { leftMargin = style.dp(12) })
        view.addView(body, LinearLayout.LayoutParams(MATCH, 0, 1f).apply { setMargins(style.dp(12), 0, style.dp(12), style.dp(8)) })
        list.adapter = adapter
        list.setOnItemClickListener { _, _, position, _ -> onRow(rows.getOrNull(position)) }
        selectSection(Section.PLAYLISTS)
        renderPlayer()
    }

    private fun buildPlayer(): View {
        val panel = style.vertical().apply { background = style.surface(DeckColors.navy, 16); setPadding(style.dp(10), style.dp(10), style.dp(10), style.dp(8)) }
        val top = style.horizontal()
        val art = FrameLayout(activity).apply { background = style.surface(StudioPalette.panelHigh, 12) }
        art.addView(StudioGlyph(activity, "music", StudioPalette.line), FrameLayout.LayoutParams(style.dp(40), style.dp(40), Gravity.CENTER))
        art.addView(cover, FrameLayout.LayoutParams(MATCH, MATCH))
        top.addView(art, LinearLayout.LayoutParams(style.dp(104), style.dp(104)))
        val texts = style.vertical()
        texts.addView(title)
        texts.addView(artist, LinearLayout.LayoutParams(MATCH, WRAP).apply { topMargin = style.dp(2) })
        heartCell.apply {
            isClickable = true; isFocusable = true; background = style.pressable(Color.TRANSPARENT, null, 24)
            addView(heart, FrameLayout.LayoutParams(style.dp(24), style.dp(24), Gravity.CENTER))
            setOnClickListener { toggleLike() }
        }
        texts.addView(heartCell, LinearLayout.LayoutParams(style.dp(48), style.dp(48)).apply { topMargin = style.dp(2); leftMargin = -style.dp(12) })
        texts.addView(openSpotify, LinearLayout.LayoutParams(WRAP, style.dp(44)).apply { topMargin = style.dp(6) })
        top.addView(texts, LinearLayout.LayoutParams(0, WRAP, 1f).apply { leftMargin = style.dp(12) })
        top.minimumHeight = style.dp(112) // a two-line title needs more, or the heart is cut off
        panel.addView(top, LinearLayout.LayoutParams(MATCH, WRAP))

        seek.progressTintList = ColorStateList.valueOf(DeckColors.mint)
        seek.thumbTintList = ColorStateList.valueOf(Color.WHITE)
        seek.progressBackgroundTintList = ColorStateList.valueOf(StudioPalette.line)
        seek.setPadding(style.dp(8), 0, style.dp(8), 0)
        seek.contentDescription = "Şarkı konumu"
        seek.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(bar: SeekBar, value: Int, fromUser: Boolean) { if (fromUser) elapsed.text = SpotifyJson.time(value) }
            override fun onStartTrackingTouch(bar: SeekBar) { seeking = true }
            override fun onStopTrackingTouch(bar: SeekBar) {
                seeking = false
                player?.let { player = it.copyAt(bar.progress); playerAt = SystemClock.elapsedRealtime() }
                control("seek", bar.progress.toString(), "Konum")
            }
        })
        panel.addView(seek, LinearLayout.LayoutParams(MATCH, style.dp(28)).apply { topMargin = style.dp(4) })
        val times = style.horizontal().apply { setPadding(style.dp(4), 0, style.dp(4), 0) }
        times.addView(elapsed, LinearLayout.LayoutParams(0, WRAP, 1f)); times.addView(length, LinearLayout.LayoutParams(0, WRAP, 1f))
        panel.addView(times)

        val controls = style.horizontal().apply { gravity = Gravity.CENTER }
        controls.addView(iconCell(shuffleCell, shuffleGlyph, "Karıştır") { toggleShuffle() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)))
        controls.addView(iconCell(FrameLayout(activity), StudioGlyph(activity, "previous", Color.WHITE), "Önceki parça") { control("previous", null, "Önceki parça") },
            LinearLayout.LayoutParams(style.dp(48), style.dp(48)).apply { leftMargin = style.dp(2) })
        val play = FrameLayout(activity).apply {
            contentDescription = "Oynat"; isClickable = true; isFocusable = true
            background = style.pressable(DeckColors.blue, null, 28)
            addView(playGlyph, FrameLayout.LayoutParams(style.dp(24), style.dp(24), Gravity.CENTER))
            setOnClickListener { togglePlay() }
        }
        controls.addView(play, LinearLayout.LayoutParams(style.dp(56), style.dp(56)).apply { leftMargin = style.dp(4); rightMargin = style.dp(4) })
        controls.addView(iconCell(FrameLayout(activity), StudioGlyph(activity, "next", Color.WHITE), "Sonraki parça") { control("next", null, "Sonraki parça") },
            LinearLayout.LayoutParams(style.dp(48), style.dp(48)).apply { rightMargin = style.dp(2) })
        controls.addView(iconCell(repeatCell, repeatGlyph, "Tekrar") { cycleRepeat() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)))
        panel.addView(controls, LinearLayout.LayoutParams(MATCH, style.dp(56)).apply { topMargin = style.dp(2) })
        return panel
    }

    private fun iconCell(cell: FrameLayout, glyph: StudioGlyph, description: String, onClick: () -> Unit): View = cell.apply {
        contentDescription = description; isClickable = true; isFocusable = true
        background = style.pressable(Color.TRANSPARENT, null, 24)
        addView(glyph, FrameLayout.LayoutParams(style.dp(22), style.dp(22), Gravity.CENTER))
        setOnClickListener { onClick() }
    }

    private fun buildCollection(): View {
        val column = style.vertical()
        Section.values().forEach { s ->
            val cell = style.vertical().apply {
                gravity = Gravity.CENTER; isClickable = true; isFocusable = true
                background = style.pressable(Color.TRANSPARENT, null, 10); setPadding(style.dp(6), 0, style.dp(6), 0)
                setOnClickListener { selectSection(s) }
            }
            val label = style.text(s.title, 13f, DeckColors.muted, bold = true, maxLines = 1, fixed = true).apply { gravity = Gravity.CENTER }
            val bar = View(activity).apply { background = style.surface(DeckColors.mint, 2) }
            cell.addView(label, LinearLayout.LayoutParams(WRAP, 0, 1f))
            cell.addView(bar, LinearLayout.LayoutParams(MATCH, style.dp(3)).apply { bottomMargin = style.dp(4) })
            tabs.addView(cell, LinearLayout.LayoutParams(WRAP, MATCH, 1f))
            tabViews[s] = label to bar
        }
        column.addView(tabScroll, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        listHeader.addView(style.glyphButton("back", "Listelere dön") { closeList() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)))
        listHeader.addView(listHeaderTitle, LinearLayout.LayoutParams(0, WRAP, 1f))
        listHeader.addView(playAll, LinearLayout.LayoutParams(WRAP, style.dp(44)))
        column.addView(listHeader, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        searchBar.addView(style.glyphButton("back", "Aramayı kapat") { leaveMode() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)))
        searchBar.addView(searchField, LinearLayout.LayoutParams(0, style.dp(44), 1f))
        searchBar.addView(style.button("Ara", Tone.PRIMARY) { runSearch() }, LinearLayout.LayoutParams(WRAP, style.dp(44)).apply { leftMargin = style.dp(6) })
        column.addView(searchBar, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        column.addView(list, LinearLayout.LayoutParams(MATCH, 0, 1f).apply { topMargin = style.dp(4) })
        return column
    }

    // ---------- lifecycle ----------
    override fun onShow() {
        visible = true
        main.removeCallbacks(poll); main.removeCallbacks(tick)
        main.post(poll); main.postDelayed(tick, 1000)
        if (loaded[section] == null) load(section, false)
    }
    override fun onHide() { visible = false; main.removeCallbacks(poll); main.removeCallbacks(tick) }
    override fun onBack(): Boolean {
        if (mode != Mode.BROWSE) { leaveMode(); return true }
        if (openList != null) { closeList(); return true }
        return false
    }
    override fun refresh(state: StudioState) {
        val was = this.state; this.state = state
        if (was.status?.spotifyRunning != state.status?.spotifyRunning || was.status?.spotify != state.status?.spotify || was.connected != state.connected) { renderPlayer(); renderRows() }
    }

    // ---------- data ----------
    private fun loadPlayer() = host.fetch("/v2/spotify/player") { result ->
        if (!visible) return@fetch
        result.onSuccess {
            val previous = player?.trackUri
            player = withPending(SpotifyJson.player(it)); playerAt = SystemClock.elapsedRealtime()
            renderPlayer()
            if (previous != player?.trackUri) adapter.notifyDataSetChanged() // move the now-playing mark only
        }.onFailure { if (player == null) renderPlayer(StudioErrors.readable(it)) }
    }

    private fun load(target: Section, refresh: Boolean) {
        if (target in loading) return
        if (target.needsScopes && state.status?.spotifyScopes == false) { renderRows(); return }
        loading.add(target); errors.remove(target); renderRows()
        host.fetch(target.path + if (refresh && target == Section.PLAYLISTS) "?refresh=true" else "") { result ->
            loading.remove(target)
            result.onSuccess { loaded[target] = if (target == Section.PLAYLISTS) SpotifyJson.playlists(it) else SpotifyJson.tracks(it) }
                .onFailure { errors[target] = StudioErrors.readable(it) }
            if (section == target && openList == null) renderRows()
        }
    }

    private fun showChrome() {
        tabScroll.visibility = if (mode == Mode.BROWSE && openList == null) View.VISIBLE else View.GONE
        listHeader.visibility = if (openList != null && mode == Mode.BROWSE || mode == Mode.QUEUE) View.VISIBLE else View.GONE
        searchBar.visibility = if (mode == Mode.SEARCH) View.VISIBLE else View.GONE
        playAll.visibility = if (mode == Mode.QUEUE) View.GONE else View.VISIBLE
        if (mode == Mode.QUEUE) listHeaderTitle.text = "Sıradaki" else openList?.let { listHeaderTitle.text = it.name }
    }
    private fun openSearch() {
        mode = Mode.SEARCH; showChrome(); renderRows(); list.setSelection(0)
        searchField.requestFocus()
        searchField.selectAll()
        inputMethods.showSoftInput(searchField, 0)
    }
    private fun openQueue() {
        hideKeyboard()
        mode = Mode.QUEUE; queue = null; queueError = null; showChrome(); renderRows(); list.setSelection(0)
        host.fetch("/v2/spotify/queue") { result ->
            if (mode != Mode.QUEUE) return@fetch
            result.onSuccess { queue = SpotifyJson.tracks(it) }.onFailure { queueError = StudioErrors.readable(it) }
            renderRows()
        }
    }
    private fun leaveMode() {
        hideKeyboard()
        mode = Mode.BROWSE; showChrome(); renderRows()
    }
    private fun hideKeyboard() {
        inputMethods.hideSoftInputFromWindow(searchField.windowToken, 0)
        view.requestFocus() // park focus on the page itself, not on the first button
        main.postDelayed({ if (visible) host.restoreImmersive() }, 400)
    }
    private fun runSearch() {
        val q = searchField.text.toString().trim()
        if (q.isEmpty()) return
        hideKeyboard()
        searchQuery = q; searchResults = null; searchError = null; searching = true; renderRows(); list.setSelection(0)
        host.fetch("/v2/spotify/search?q=" + java.net.URLEncoder.encode(q, "UTF-8")) { result ->
            if (searchQuery != q) return@fetch
            searching = false
            result.onSuccess { searchResults = SpotifyJson.results(it) }.onFailure { searchError = StudioErrors.readable(it) }
            if (mode == Mode.SEARCH) renderRows()
        }
    }
    private fun addToQueue(item: SpotifyTrackItem) =
        host.command("/v2/spotify/queue", JSONObject().put("trackUri", item.uri), "Sıraya ekle") { outcome ->
            flash(if (outcome.kind == StudioOutcomeKind.SUCCESS) "Sıraya eklendi · ${item.name}" else outcome.message, StudioUi.outcomeColor(outcome.kind))
        }

    private fun openPlaylist(item: SpotifyPlaylistItem) {
        playlistScroll = list.firstVisiblePosition to (list.getChildAt(0)?.top ?: 0)
        openList = item; openTracks = null; openError = null
        showChrome()
        renderRows(); list.setSelection(0)
        host.fetch("/v2/spotify/playlist/${item.id}") { result ->
            if (openList?.id != item.id) return@fetch
            result.onSuccess { openTracks = SpotifyJson.tracks(it) }.onFailure { openError = StudioErrors.readable(it) }
            renderRows()
        }
    }

    private fun closeList() {
        openList = null; openTracks = null
        showChrome()
        renderRows(); list.setSelectionFromTop(playlistScroll.first, playlistScroll.second)
    }

    private fun selectSection(target: Section) {
        if (openList != null || mode != Mode.BROWSE) { openList = null; openTracks = null; mode = Mode.BROWSE; showChrome() }
        section = target
        tabViews.forEach { (s, views) ->
            views.first.setTextColor(if (s == target) Color.WHITE else DeckColors.muted)
            views.second.visibility = if (s == target) View.VISIBLE else View.INVISIBLE
        }
        tabViews[target]?.first?.let { label -> tabScroll.post { tabScroll.smoothScrollTo(maxOf(0, (label.parent as View).left - style.dp(24)), 0) } }
        renderRows(); list.setSelection(0)
        if (loaded[target] == null && visible) load(target, false)
    }

    // ---------- commands ----------
    private fun control(command: String, value: String?, label: String) {
        val body = JSONObject().apply { if (value != null) put("value", value) }
        host.command("/v2/spotify/control/$command", body, label) { outcome -> report(outcome); if (outcome.kind == StudioOutcomeKind.SUCCESS) refreshSoon() }
    }
    private fun play(contextUri: String?, trackUri: String?, label: String) {
        val body = JSONObject().apply { contextUri?.let { put("contextUri", it) }; trackUri?.let { put("trackUri", it) } }
        host.command("/v2/spotify/play", body, label) { outcome -> report(outcome); if (outcome.kind == StudioOutcomeKind.SUCCESS) refreshSoon() }
    }
    private fun launch() = host.command("/v2/spotify/launch", JSONObject(), "Spotify") { outcome -> report(outcome); if (outcome.kind == StudioOutcomeKind.SUCCESS) main.postDelayed({ if (visible) loadPlayer() }, 3000) }
    private fun togglePlay() { val p = player; control(if (p?.isPlaying == true) "pause" else "resume", null, if (p?.isPlaying == true) "Duraklat" else "Oynat") }
    private fun toggleShuffle() {
        val p = player ?: return
        val target = !p.shuffle
        pendingShuffle = target to SystemClock.elapsedRealtime() + 6000
        player = p.copyModes(shuffle = target); renderPlayer() // show the choice at once
        host.command("/v2/spotify/control/shuffle", JSONObject().put("value", target.toString()), if (target) "Karıştırma açık" else "Karıştırma kapalı") { outcome ->
            if (outcome.kind != StudioOutcomeKind.SUCCESS) { pendingShuffle = null; player = player?.copyModes(shuffle = !target); renderPlayer(); report(outcome) }
            else main.postDelayed({ if (visible) loadPlayer() }, 2500)
        }
    }
    private fun cycleRepeat() {
        val p = player ?: return
        val previous = p.repeat
        val next = when (previous) { "off" -> "context"; "context" -> "track"; else -> "off" }
        pendingRepeat = next to SystemClock.elapsedRealtime() + 6000
        player = p.copyModes(repeat = next); renderPlayer()
        host.command("/v2/spotify/control/repeat", JSONObject().put("value", next), when (next) { "context" -> "Listeyi tekrarla"; "track" -> "Şarkıyı tekrarla"; else -> "Tekrar kapalı" }) { outcome ->
            if (outcome.kind != StudioOutcomeKind.SUCCESS) { pendingRepeat = null; player = player?.copyModes(repeat = previous); renderPlayer(); report(outcome) }
            else main.postDelayed({ if (visible) loadPlayer() }, 2500)
        }
    }
    /** Keeps a just-chosen shuffle/repeat until Spotify confirms it or 6 s pass. */
    private fun withPending(fresh: SpotifyPlayerState): SpotifyPlayerState {
        val now = SystemClock.elapsedRealtime()
        var result = fresh
        pendingShuffle?.let { (value, until) -> if (fresh.shuffle == value || now > until) pendingShuffle = null else result = result.copyModes(shuffle = value) }
        pendingRepeat?.let { (value, until) -> if (fresh.repeat == value || now > until) pendingRepeat = null else result = result.copyModes(repeat = value) }
        return result
    }
    private fun toggleLike() {
        val p = player ?: return; val uri = p.trackUri ?: return
        if (state.status?.spotifyScopes == false) { flash("Beğenmek için bilgisayarda Spotify'a yeniden bağlanın.", DeckColors.coral); return }
        if (likeBusy) return
        val target = p.liked != true
        likeBusy = true
        host.command("/v2/spotify/like", JSONObject().put("trackUri", uri).put("liked", target), if (target) "Beğen" else "Beğeniyi kaldır") { outcome ->
            likeBusy = false; report(outcome)
            if (outcome.kind == StudioOutcomeKind.SUCCESS) { player = (player ?: p).copyLiked(target); playerAt = SystemClock.elapsedRealtime(); renderPlayer(); loaded.remove(Section.LIKED); if (section == Section.LIKED) load(Section.LIKED, true) }
        }
    }
    private fun refreshSoon() = main.postDelayed({ if (visible) loadPlayer() }, 700)
    private fun report(outcome: StudioOutcome) { if (outcome.kind != StudioOutcomeKind.SUCCESS) flash(outcome.message, StudioUi.outcomeColor(outcome.kind)) }
    private fun flash(text: String, color: Int) {
        flashUntil = SystemClock.elapsedRealtime() + 4000
        deviceText.text = text; deviceText.setTextColor(color)
        main.postDelayed({ if (SystemClock.elapsedRealtime() >= flashUntil) renderDevice() }, 4100)
    }

    private fun onRow(row: Row?) {
        when (row) {
            is Row.Playlist -> openPlaylist(row.item)
            is Row.Track -> if (!row.queued) play(row.contextUri, row.item.uri, row.item.name)
            is Row.Result -> if (row.item.kind == "track") play(null, row.item.uri, row.item.name) else play(row.item.uri, null, row.item.name)
            is Row.Message -> row.onAction?.invoke()
            else -> {}
        }
    }

    // ---------- rendering ----------
    private fun renderDevice() {
        if (SystemClock.elapsedRealtime() < flashUntil) return
        deviceText.setTextColor(DeckColors.muted)
        deviceText.text = player?.device?.let { "Cihaz · $it" } ?: ""
    }

    private fun renderPlayer(error: String? = null) {
        val st = state.status
        val p = player
        val has = p?.available == true && p.title != null
        val closed = st?.spotify == true && st.spotifyRunning == false
        title.text = when {
            !state.connected -> "Bilgisayar bağlantısı bekleniyor"
            st?.spotify == false -> "Spotify bağlı değil"
            has -> p!!.title
            closed -> "Spotify bilgisayarda kapalı"
            error != null -> "Şimdi çalan okunamadı"
            p == null -> "Yükleniyor…"
            else -> "Şu an çalan yok"
        }
        artist.text = when {
            st?.spotify == false -> "Studio › Ses ve medya bölümünden bağlanın."
            has -> p!!.artists ?: ""
            error != null -> error
            closed -> ""
            p != null -> "Bir şarkı seçerek başla."
            else -> ""
        }
        fitTitle()
        artist.maxLines = if (has) 1 else 2
        openSpotify.visibility = if (closed && !has) View.VISIBLE else View.GONE
        heartCell.visibility = if (has) View.VISIBLE else View.GONE
        heart.kind = if (p?.liked == true) "heartFill" else "heart"
        heart.ink = if (p?.liked == true) DeckColors.coral else Color.WHITE
        heartCell.contentDescription = if (p?.liked == true) "Beğenildi, kaldırmak için dokun" else "Beğen"
        playGlyph.kind = if (p?.isPlaying == true) "pause" else "playOnly"
        (playGlyph.parent as? View)?.contentDescription = if (p?.isPlaying == true) "Duraklat" else "Oynat"
        val shuffle = p?.shuffle == true
        shuffleGlyph.ink = if (shuffle) DeckColors.mint else Color.WHITE
        shuffleCell.contentDescription = if (shuffle) "Karıştırma açık" else "Karıştırma kapalı"
        repeatGlyph.kind = if (p?.repeat == "track") "repeatOne" else "repeat"
        repeatGlyph.ink = if (p?.repeat == "off" || p == null) Color.WHITE else DeckColors.mint
        repeatCell.contentDescription = when (p?.repeat) { "context" -> "Tekrar: liste"; "track" -> "Tekrar: şarkı"; else -> "Tekrar kapalı" }
        listOf(shuffleCell, repeatCell).forEach { it.isEnabled = has; it.alpha = if (has) 1f else 0.4f }
        seek.isEnabled = has && (p?.durationMs ?: 0) > 0
        renderProgress(); renderDevice()
        bind(cover, p?.image.takeIf { has })
    }

    /** Shrinks the title (17 → 13 sp) until its longest word fits, so a long single word is never split mid-word. */
    private fun fitTitle() {
        val width = title.width.takeIf { it > 0 } ?: run { title.post { fitTitle() }; return }
        val paint = android.text.TextPaint(title.paint)
        val longest = title.text.split(' ').maxByOrNull { it.length } ?: ""
        var size = 17f
        while (size > 13f) {
            paint.textSize = size * activity.resources.displayMetrics.scaledDensity
            if (paint.measureText(longest) <= width) break
            size -= 1f
        }
        if (title.textSize != size * activity.resources.displayMetrics.scaledDensity) title.setTextSize(android.util.TypedValue.COMPLEX_UNIT_SP, size)
    }

    private fun currentProgress(): Int {
        val p = player ?: return 0
        val running = if (p.isPlaying) (SystemClock.elapsedRealtime() - playerAt).toInt() else 0
        return (p.progressMs + running).coerceIn(0, maxOf(p.durationMs, 0))
    }

    private fun renderProgress() {
        if (seeking) return
        val duration = player?.durationMs ?: 0
        seek.max = duration.coerceAtLeast(1); seek.progress = currentProgress()
        elapsed.text = SpotifyJson.time(currentProgress()); length.text = SpotifyJson.time(duration)
    }

    private fun renderRows() {
        val st = state.status
        rows = when {
            !state.connected -> listOf(Row.Message("Bilgisayar bağlantısı bekleniyor.", DeckColors.muted))
            st?.spotify == false -> listOf(Row.Message("Bilgisayarda Studio › Ses ve medya bölümünden Spotify'a bağlanın.", DeckColors.muted))
            mode == Mode.SEARCH -> {
                val results = searchResults
                when {
                    searching -> List(4) { Row.Skeleton }
                    searchError != null -> listOf(Row.Message(searchError!!, DeckColors.coral, "Yeniden dene") { runSearch() })
                    results == null -> listOf(Row.Message("Şarkı, albüm ya da sanatçı adını yazıp Ara'ya dokunun. Şarkının yanındaki + ile sıraya ekleyebilirsiniz.", DeckColors.muted))
                    results.isEmpty() -> listOf(Row.Message("“$searchQuery” için sonuç bulunamadı.", DeckColors.muted))
                    else -> results.map { Row.Result(it) }
                }
            }
            mode == Mode.QUEUE -> {
                val items = queue
                when {
                    items == null && queueError == null -> List(3) { Row.Skeleton }
                    items == null -> listOf(Row.Message(queueError ?: "Sıra okunamadı.", DeckColors.coral, "Yeniden dene") { openQueue() })
                    items.isEmpty() -> listOf(Row.Message("Sırada şarkı yok. Bir şarkının yanındaki + ile ekleyebilirsiniz.", DeckColors.muted))
                    else -> items.map { Row.Track(it, null, queued = true) }
                }
            }
            openList != null -> {
                val tracks = openTracks; val err = openError; val ctx = openList!!.uri
                when {
                    tracks == null && err == null -> List(4) { Row.Skeleton }
                    tracks == null -> listOf(Row.Message(err ?: "İçerik yüklenemedi.", DeckColors.coral, "Yeniden dene") { openList?.let { openPlaylist(it) } })
                    tracks.isEmpty() -> listOf(Row.Message("Bu listede çalınabilir şarkı yok.", DeckColors.muted))
                    else -> tracks.map { Row.Track(it, ctx) } +
                        if (openList!!.total > tracks.size) listOf(Row.Message("İlk ${tracks.size} şarkı gösteriliyor.", DeckColors.muted)) else emptyList()
                }
            }
            section.needsScopes && st?.spotifyScopes == false -> listOf(Row.Message(
                "${section.longName} için Spotify yeni bir izin istiyor. Bilgisayarda Studio › Ses ve medya › Spotify bölümünden bir kez yeniden bağlanın.", DeckColors.muted))
            else -> {
                val data = loaded[section]; val err = errors[section]
                when {
                    data == null && err == null -> List(4) { Row.Skeleton }
                    data == null -> listOf(Row.Message(err ?: "İçerik yüklenemedi.", DeckColors.coral, "Yeniden dene") { load(section, true) })
                    section == Section.PLAYLISTS -> (data as List<*>).filterIsInstance<SpotifyPlaylistItem>().map { Row.Playlist(it) }
                        .ifEmpty { listOf(Row.Message("Hesabınızda çalma listesi bulunamadı.", DeckColors.muted)) }
                    else -> (data as List<*>).filterIsInstance<SpotifyTrackItem>().map { Row.Track(it, null) }
                        .ifEmpty { listOf(Row.Message(when (section) {
                            Section.LIKED -> "Henüz beğendiğin bir şarkı yok."
                            Section.TOP -> "Son haftalarda yeterli dinleme yok."
                            else -> "Henüz son çalınan şarkı yok." }, DeckColors.muted)) }
                }
            }
        }
        adapter.notifyDataSetChanged()
    }

    private inner class RowAdapter : BaseAdapter() {
        override fun getCount() = rows.size
        override fun getItem(position: Int) = rows[position]
        override fun getItemId(position: Int) = position.toLong()
        override fun getViewTypeCount() = 3
        override fun getItemViewType(position: Int) = when (rows[position]) { is Row.Message -> 1; Row.Skeleton -> 2; else -> 0 }
        override fun isEnabled(position: Int) = when (val r = rows[position]) { is Row.Message -> r.onAction != null; Row.Skeleton -> false; is Row.Track -> !r.queued; else -> true }
        override fun getView(position: Int, convertView: View?, parent: ViewGroup): View = when (val row = rows[position]) {
            is Row.Message -> message(convertView as? LinearLayout, row)
            Row.Skeleton -> (convertView ?: skeleton())
            is Row.Playlist -> item(convertView as? ItemRow, row.item.image, row.item.name, "${row.item.total} şarkı", player?.contextUri == row.item.uri, null)
            is Row.Track -> item(convertView as? ItemRow, row.item.image, row.item.name, row.item.artists, !row.queued && player?.trackUri == row.item.uri,
                if (row.queued) null else ({ addToQueue(row.item) }))
            is Row.Result -> {
                val r = row.item
                val track = r.kind == "track"
                item(convertView as? ItemRow, r.image, r.name, r.detail, track && player?.trackUri == r.uri,
                    if (track) ({ addToQueue(SpotifyTrackItem(r.uri, r.name, r.detail, "", 0, r.image)) }) else null, round = r.kind == "artist")
            }
        }
    }

    /** 52 dp row: transparent at rest, navy when pressed; the playing item gets a mint stripe, mint title and equalizer. */
    private inner class ItemRow : LinearLayout(activity) {
        val stripe = View(activity).apply { background = style.surface(DeckColors.mint, 2) }
        val thumb = ImageView(activity).apply { scaleType = ImageView.ScaleType.CENTER_CROP; background = style.surface(StudioPalette.panelHigh, 7); clipToOutline = true }
        val name = style.text("", 14f, Color.WHITE, bold = true, maxLines = 1)
        val detail = style.text("", 12f, DeckColors.muted, maxLines = 1)
        val eq = StudioGlyph(activity, "equalizer", DeckColors.mint)
        val add = FrameLayout(activity).apply {
            contentDescription = "Sıraya ekle"; isClickable = true; isFocusable = false
            background = style.pressable(Color.TRANSPARENT, null, 20)
            addView(StudioGlyph(activity, "queueAdd", DeckColors.muted), FrameLayout.LayoutParams(style.dp(20), style.dp(20), Gravity.CENTER))
        }
        init {
            descendantFocusability = ViewGroup.FOCUS_BLOCK_DESCENDANTS
            orientation = HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
            background = style.pressable(Color.TRANSPARENT, null, 10)
            layoutParams = AbsListView.LayoutParams(MATCH, style.dp(52))
            addView(stripe, LayoutParams(style.dp(3), style.dp(28)))
            addView(thumb, LayoutParams(style.dp(40), style.dp(40)).apply { leftMargin = style.dp(5) })
            val texts = style.vertical()
            name.ellipsize = TextUtils.TruncateAt.END; detail.ellipsize = TextUtils.TruncateAt.END
            texts.addView(name); texts.addView(detail)
            addView(texts, LayoutParams(0, WRAP, 1f).apply { leftMargin = style.dp(10) })
            addView(eq, LayoutParams(style.dp(16), style.dp(16)).apply { leftMargin = style.dp(8); rightMargin = style.dp(4) })
            addView(add, LayoutParams(style.dp(44), style.dp(44)))
        }
    }

    private fun item(reuse: ItemRow?, image: String?, name: String, detail: String, current: Boolean, onAdd: (() -> Unit)?, round: Boolean = false): View = (reuse ?: ItemRow()).apply {
        add.visibility = if (onAdd != null) View.VISIBLE else View.GONE
        add.setOnClickListener { onAdd?.invoke() }
        thumb.background = style.surface(StudioPalette.panelHigh, if (round) 20 else 7)
        this.name.text = name; this.name.setTextColor(if (current) DeckColors.mint else Color.WHITE)
        this.detail.text = detail
        stripe.visibility = if (current) View.VISIBLE else View.INVISIBLE
        eq.visibility = if (current) View.VISIBLE else View.GONE
        contentDescription = "$name, $detail" + if (current) ", şu an çalıyor" else ""
        bind(thumb, image)
    }

    private fun skeleton(): View = style.horizontal().apply {
        gravity = Gravity.CENTER_VERTICAL; layoutParams = AbsListView.LayoutParams(MATCH, style.dp(52)); setPadding(style.dp(8), 0, 0, 0)
        addView(View(activity).apply { background = style.surface(StudioPalette.panel, 7) }, LinearLayout.LayoutParams(style.dp(40), style.dp(40)))
        val bars = style.vertical()
        bars.addView(View(activity).apply { background = style.surface(StudioPalette.panel, 4) }, LinearLayout.LayoutParams(style.dp(140), style.dp(12)))
        bars.addView(View(activity).apply { background = style.surface(StudioPalette.panel, 4) }, LinearLayout.LayoutParams(style.dp(90), style.dp(10)).apply { topMargin = style.dp(8) })
        addView(bars, LinearLayout.LayoutParams(WRAP, WRAP).apply { leftMargin = style.dp(10) })
        importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
    }

    private fun message(reuse: LinearLayout?, row: Row.Message): View = (reuse ?: style.vertical().apply {
        layoutParams = AbsListView.LayoutParams(MATCH, WRAP); setPadding(style.dp(8), style.dp(12), style.dp(8), style.dp(12))
        addView(style.para("", 13f, DeckColors.muted)); addView(style.button("", Tone.NEUTRAL) { }, LinearLayout.LayoutParams(WRAP, style.dp(44)).apply { topMargin = style.dp(8) })
    }).apply {
        (getChildAt(0) as TextView).apply { text = row.text; setTextColor(row.color) }
        (getChildAt(1) as DeckButton).apply {
            visibility = if (row.action != null) View.VISIBLE else View.GONE
            text = row.action ?: ""; setOnClickListener { row.onAction?.invoke() }
        }
    }

    // ---------- images ----------
    private fun bind(view: ImageView, key: String?) {
        view.tag = key
        if (key == null) { view.setImageDrawable(null); return }
        images.get(key)?.let { view.setImageBitmap(it); return }
        view.setImageDrawable(null)
        host.fetchImage("/v2/spotify/image/$key") { result ->
            result.exceptionOrNull()?.let {
                android.util.Log.w("OmnexSpotify", "image $key: $it")
                // One delayed retry per key per 30 s, only if the same view still shows this item.
                val now = SystemClock.elapsedRealtime()
                if ((imageRetry[key] ?: 0L) < now) { imageRetry[key] = now + 30_000; main.postDelayed({ if (visible && view.tag == key && images.get(key) == null) bind(view, key) }, 3000) }
            }
            val bitmap = result.getOrNull()?.let { decode(it).also { b -> if (b == null) android.util.Log.w("OmnexSpotify", "image $key: decode null, ${it.optString("data").length} chars") } } ?: return@fetchImage
            images.put(key, bitmap)
            if (view.tag == key) view.setImageBitmap(bitmap)
        }
    }
    private fun decode(json: JSONObject): Bitmap? = try {
        val bytes = Base64.decode(json.optString("data"), Base64.DEFAULT)
        if (bytes.isEmpty() || bytes.size > 600 * 1024) null else BitmapFactory.decodeByteArray(bytes, 0, bytes.size)
    } catch (_: IllegalArgumentException) { null }

    private fun SpotifyPlayerState.copyModes(shuffle: Boolean = this.shuffle, repeat: String = this.repeat) = SpotifyPlayerState(available, isPlaying, title, artists, image, progressMs, durationMs, shuffle, repeat, device, contextUri, trackUri, liked)
    private fun SpotifyPlayerState.copyAt(progress: Int) = SpotifyPlayerState(available, isPlaying, title, artists, image, progress, durationMs, shuffle, repeat, device, contextUri, trackUri, liked)
    private fun SpotifyPlayerState.copyLiked(value: Boolean) = SpotifyPlayerState(available, isPlaying, title, artists, image, currentProgress(), durationMs, shuffle, repeat, device, contextUri, trackUri, value)

    companion object {
        /** Shared across openings; covers are small (≤640 px) and bounded to 80 entries. */
        private val images = LruCache<String, Bitmap>(80)
    }
}

package tr.omnex.deck

import android.app.Activity
import android.content.res.ColorStateList
import android.graphics.Color
import android.os.SystemClock
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.widget.FrameLayout
import android.widget.HorizontalScrollView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.SeekBar
import android.widget.TextView
import org.json.JSONObject
import java.util.Locale

// --- Contract between StudioActivity and its sheets ------------------------------------------------------------

/** Snapshot handed to every open sheet on each poll, stale transition, pause and busy change. */
internal class StudioState(
    val active: Boolean,
    val connected: Boolean,
    val issue: LinkIssue,
    val reason: String,
    val status: StudioStatus?,
    val telemetryFresh: Boolean,
    val sampledAtElapsed: Long,
    val busy: Boolean,
    val editMode: Boolean,
    val cleanWaitSeconds: Int,
    val workspace: StudioWorkspace?,
    val workspaceFromCache: Boolean,
    val workspaceNote: String?,
    val catalog: StudioCatalog,
    val lastFailure: CommandFailure?
) {
    val canCommand: Boolean get() = active && connected && !busy && !editMode
    fun ageSeconds(): Long = ((SystemClock.elapsedRealtime() - sampledAtElapsed) / 1000).coerceAtLeast(0)

    /** Adapter for the existing telemetry sheets: stale samples are passed as "no data", never as current values. */
    fun telemetry(): TelemetryState {
        val fresh = connected && telemetryFresh && status != null
        val shownIssue = when { !connected -> issue; !fresh -> LinkIssue.STALE; else -> LinkIssue.NONE }
        val shownReason = if (connected && !fresh) "Sensör verisi güncel değil; yenilenmesi bekleniyor." else reason
        return TelemetryState(connected, if (fresh) status?.raw else null, sampledAtElapsed, shownIssue, shownReason,
            busy || editMode, true, active, cleanWaitSeconds)
    }
}

internal interface StudioLive { fun refresh(state: StudioState) }

internal sealed class StudioSaveResult(val message: String) {
    class Saved(val workspace: StudioWorkspace) : StudioSaveResult("Kaydedildi.")
    class Conflict(message: String) : StudioSaveResult(message)
    class Rejected(message: String) : StudioSaveResult(message)
    class Failed(message: String) : StudioSaveResult(message)
}

internal enum class StudioOutcomeKind { SUCCESS, FAILED, UNKNOWN }
internal class StudioOutcome(val kind: StudioOutcomeKind, val message: String)

internal interface StudioHost {
    val activity: Activity
    val icons: StudioIconCache
    fun state(): StudioState
    fun present(sheet: DeckSheet, live: StudioLive? = null)
    fun loadCatalog(force: Boolean)
    fun saveWorkspace(base: StudioWorkspace, candidate: StudioWorkspace, done: (StudioSaveResult) -> Unit)
    fun reloadWorkspace()
    fun openEditor(tileId: String)
    /** Returns false when the command was not dispatched (offline, busy, edit mode); nothing is queued. */
    fun system(action: String, body: JSONObject, label: String, done: (StudioOutcome) -> Unit): Boolean
    fun cleanMemory()
    fun openMemory()
    fun selectPage(profileId: String, pageId: String)
    /** GET on a worker; [done] runs on the main thread. Skipped (failure) when USB is not connected. */
    fun fetch(path: String, done: (Result<JSONObject>) -> Unit)
    /** Like [fetch] but on a separate worker, so cover art never delays lists or the player. */
    fun fetchImage(path: String, done: (Result<JSONObject>) -> Unit)
    /** One replay-protected POST through the normal single-command path. */
    fun command(path: String, body: JSONObject, label: String, done: (StudioOutcome) -> Unit): Boolean
    /** Shows the full-screen page of an integrated app ("spotify") in place of the deck. */
    fun openAppPage(key: String)
    /** Hides the system bars again after the keyboard brought them back; does nothing while they are hidden. */
    fun restoreImmersive()
    fun closeAppPage()
    fun repair()
    fun retryNow()
}

internal object StudioUi {
    fun watcher(onChange: (String) -> Unit): TextWatcher = object : TextWatcher {
        override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
        override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
        override fun afterTextChanged(s: Editable?) { onChange(s?.toString() ?: "") }
    }

    fun section(style: DeckStyle, text: String): TextView =
        style.text(text.uppercase(Locale("tr", "TR")), 11f, DeckColors.mint, bold = true, maxLines = 1, fixed = true).apply {
            letterSpacing = 0.08f; setPadding(0, style.dp(6), 0, style.dp(4))
        }

    fun chip(style: DeckStyle, label: String, selected: Boolean, onClick: () -> Unit): DeckButton = style.button(label, Tone.NEUTRAL) { onClick() }.apply {
        background = style.pressable(if (selected) DeckColors.blue else StudioPalette.panelHigh, if (selected) DeckColors.mint else null, 24, 2)
        setTextSize(TypedValue.COMPLEX_UNIT_DIP, 14f); setPadding(style.dp(16), 0, style.dp(16), 0)
        isSelected = selected; contentDescription = if (selected) "$label, seçili" else label
    }

    fun glyphCell(style: DeckStyle, kind: String, description: String, onClick: () -> Unit): FrameLayout = FrameLayout(style.context).apply {
        contentDescription = description; isClickable = true; isFocusable = true
        background = style.pressable(StudioPalette.panelHigh, null, 14)
        addView(StudioGlyph(context, kind), FrameLayout.LayoutParams(style.dp(24), style.dp(24), Gravity.CENTER))
        setOnClickListener { onClick() }
        minimumWidth = style.dp(48); minimumHeight = style.dp(48)
    }

    fun headerClose(style: DeckStyle, onClick: () -> Unit): View = style.glyphButton("close", "Kapat") { onClick() }.apply { minimumWidth = style.dp(48) }

    fun outcomeColor(kind: StudioOutcomeKind): Int = when (kind) {
        StudioOutcomeKind.SUCCESS -> DeckColors.mint; StudioOutcomeKind.UNKNOWN -> StudioPalette.amber; StudioOutcomeKind.FAILED -> DeckColors.coral
    }

    fun confirm(host: StudioHost, title: String, message: String, confirmLabel: String, tone: Tone, onConfirm: () -> Unit) {
        val sheet = DeckSheet(host.activity, title, "Onay vermeden hiçbir şey değişmez")
        val s = sheet.style
        val box = s.vertical().apply { setPadding(s.dp(16), s.dp(10), s.dp(16), s.dp(12)) }
        box.addView(s.para(message, 15f))
        val row = s.horizontal()
        row.addView(s.button("Vazgeç") { sheet.dismiss() }, LinearLayout.LayoutParams(0, s.dp(48), 1f).apply { rightMargin = s.dp(8) })
        row.addView(s.button(confirmLabel, tone) { sheet.dismiss(); onConfirm() }, LinearLayout.LayoutParams(0, s.dp(48), 1f))
        box.addView(row, s.lp(MATCH, WRAP, top = 12))
        sheet.setContent(ScrollView(host.activity).apply { addView(box) })
        host.present(sheet)
    }

    fun windowsHint(style: DeckStyle, text: String): View = style.horizontal().apply {
        background = style.surface(StudioPalette.panel, 12, StudioPalette.line, 1)
        setPadding(style.dp(10), style.dp(8), style.dp(10), style.dp(8))
        addView(StudioGlyph(context, "app", DeckColors.mint), LinearLayout.LayoutParams(style.dp(18), style.dp(18)))
        addView(style.text(text, 12f, DeckColors.muted).apply { setPadding(style.dp(8), 0, 0, 0) }, LinearLayout.LayoutParams(0, WRAP, 1f))
    }
}

// --- Quick editor ----------------------------------------------------------------------------------------------

/**
 * Full-screen draft editor for one tile (Ad / Eylem / Simge / Renk). The draft is based on [base]; saving uses
 * expectedRevision = base.revision, so a concurrent Windows edit is rejected (409) and the draft is preserved.
 */
internal class StudioQuickEditor(
    private val host: StudioHost,
    private val base: StudioWorkspace,
    private val profile: StudioProfile,
    private val page: StudioPage,
    private val original: StudioTile,
    private val isNew: Boolean
) : StudioLive {
    private val activity = host.activity
    val sheet = DeckSheet(activity, if (isNew) "Yeni tuş" else "Tuşu düzenle", "${profile.name} · ${page.name}", showClose = false)
    private val style = sheet.style
    private var draft = original
    private var saving = false
    private var conflict: String? = null
    private var state: StudioState = host.state()
    private var tab = 0
    private var catalogSeen: StudioCatalog? = null
    private var appQuery = ""
    private var appResults: LinearLayout? = null
    private var validation: TextView? = null
    private var counter: TextView? = null
    private val preview = StudioTileView(activity, host.icons).apply {
        isClickable = false; isFocusable = false; importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
    }
    private val saveButton = style.button("Kaydet", Tone.PRIMARY, header = true) { save() }
    private val noteView = style.para("", 13f, DeckColors.muted)
    private val reloadButton = style.button("Güncel sürümü yükle", Tone.PRIMARY) { reload() }
    private val tabBody = style.vertical().apply { setPadding(0, style.dp(8), 0, style.dp(16)) }
    private val tabs = TabBar(activity, style, listOf("Ad", "Eylem", "Simge", "Renk")) { index -> tab = index; renderTab() }
    private val dirty: Boolean get() = isNew || draft != original
    private val baseStale: Boolean get() = state.workspace?.let { it.revision != base.revision } == true

    init {
        sheet.addAction(saveButton)
        sheet.addAction(StudioUi.headerClose(style) { attemptClose() })
        sheet.onBack = { if (dirty && !saving) { confirmDiscard(); true } else false }

        val body = style.horizontal().apply { gravity = Gravity.TOP }
        val side = style.vertical().apply { setPadding(style.dp(12), style.dp(10), style.dp(10), style.dp(12)) }
        val frame = FrameLayout(activity)
        val (pw, ph) = previewSize()
        frame.addView(preview, FrameLayout.LayoutParams(pw, ph, Gravity.CENTER))
        side.addView(frame, LinearLayout.LayoutParams(MATCH, style.dp(104)))
        side.addView(style.note("Sütun ${original.column + 1}, satır ${original.row + 1} · ${original.width}×${original.height}. Boyut ve sırayı Windows Studio ile düzenle."), style.lp(MATCH, WRAP, top = 4))
        side.addView(noteView, style.lp(MATCH, WRAP, top = 2))
        reloadButton.visibility = View.GONE
        side.addView(reloadButton, style.lp(MATCH, style.dp(48), top = 6))
        side.addView(style.button("Atamayı kaldır", Tone.QUIET) { changeAction(StudioAction()); renderTab() }, style.lp(MATCH, style.dp(48), top = 6))
        if (!isNew) side.addView(style.button("Tuşu kaldır", Tone.DANGER) { confirmRemove() }, style.lp(MATCH, style.dp(48), top = 6))
        val sideScroll = ScrollView(activity).apply { addView(side) }
        body.addView(sideScroll, LinearLayout.LayoutParams(style.dp(200), MATCH))
        body.addView(View(activity).apply { setBackgroundColor(StudioPalette.panel) }, LinearLayout.LayoutParams(style.dp(1), MATCH))
        val mainColumn = style.vertical().apply { setPadding(style.dp(10), style.dp(8), style.dp(12), 0) }
        mainColumn.addView(tabs, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        mainColumn.addView(ScrollView(activity).apply { addView(tabBody); isFillViewport = true }, LinearLayout.LayoutParams(MATCH, 0, 1f))
        body.addView(mainColumn, LinearLayout.LayoutParams(0, MATCH, 1f))
        sheet.setContent(body)
        // With the keyboard open on a 320 dp tall screen the preview column is hidden so the field stays visible.
        sheet.onHeightChanged = { height -> sideScroll.visibility = if (height < style.dp(230)) View.GONE else View.VISIBLE }
        tab = if (original.action.kind == "none") 1 else 0
        tabs.select(tab, notify = false)
        renderTab(); updatePreview(); updateStatus()
    }

    private fun previewSize(): Pair<Int, Int> {
        val w = original.width * 88f + (original.width - 1) * 6f; val h = original.height * 68f + (original.height - 1) * 6f
        val scale = minOf(176f / w, 100f / h, 1f)
        return style.dp((w * scale).toInt()) to style.dp((h * scale).toInt())
    }

    override fun refresh(state: StudioState) {
        this.state = state
        if (tab == 1 && draft.action.kind == "app" && catalogSeen !== state.catalog) renderAppResults()
        updateStatus()
    }

    private fun updatePreview() {
        preview.tile = draft
        preview.caption = StudioText.describe(draft.action, state.catalog)
        preview.unavailable = draft.action.kind == "app" && state.catalog.loaded && state.catalog.byId[draft.action.target] == null
    }

    private fun show(text: String, color: Int) { noteView.text = text; noteView.setTextColor(color) }

    private fun updateStatus() {
        val stale = baseStale
        when {
            saving -> show("Kaydediliyor…", Color.WHITE)
            conflict != null -> show("${conflict} Taslağın korunuyor; güncel sürümü yükleyince taslak silinir.", DeckColors.coral)
            stale -> show("Windows'ta profil değişti. Bu taslak eski sürüme dayandığı için kaydedilemez; güncel sürümü yükle.", StudioPalette.amber)
            !state.connected -> show("USB bağlı değil. Taslak hazırlayabilirsin; Kaydet bağlantı gelince açılır. Sessizce sıraya alınmaz.", StudioPalette.amber)
            noteView.currentTextColor == DeckColors.coral && noteView.text.isNotEmpty() -> Unit // keep the last validation/host error visible
            !dirty -> show("Değişiklik yok.", DeckColors.muted)
            else -> show("Kaydedilmemiş değişiklikler var.", DeckColors.muted)
        }
        reloadButton.visibility = if (conflict != null || stale) View.VISIBLE else View.GONE
        saveButton.isEnabled = state.connected && !saving && dirty && conflict == null && !stale
        sheet.setSubtitle("${profile.name} · ${page.name}" + if (dirty) " · taslak" else "")
    }

    // --- Tabs ---

    private fun renderTab() {
        tabBody.removeAllViews(); appResults = null; validation = null; counter = null
        when (tab) {
            0 -> renderName()
            1 -> renderAction()
            2 -> renderIcons()
            else -> renderColors()
        }
    }

    private fun renderName() {
        tabBody.addView(StudioUi.section(style, "Tuş adı"))
        val field = style.field("Tuş adı", StudioRules.LABEL_MAX)
        field.setText(draft.label); field.setSelection(field.text.length)
        field.addTextChangedListener(StudioUi.watcher { text -> draft = draft.copy(label = text); updateCounter(); updatePreview(); clearError(); updateStatus() })
        tabBody.addView(field, LinearLayout.LayoutParams(MATCH, WRAP))
        val count = style.note("")
        counter = count
        tabBody.addView(count)
        updateCounter()
        val suggestion = StudioText.suggestedLabel(draft.action, state.catalog)
        if (suggestion != draft.label && draft.action.kind != "none") {
            tabBody.addView(StudioUi.chip(style, "Öneri: $suggestion", false) { field.setText(suggestion); field.setSelection(field.text.length) },
                LinearLayout.LayoutParams(WRAP, style.dp(48)).apply { topMargin = style.dp(4) })
        }
        tabBody.addView(StudioUi.windowsHint(style, "Ad, eylem, simge ve renk telefonda değişir. Yeniden boyutlandırma ve sıralama için Windows Studio ile düzenle."), style.lp(MATCH, WRAP, top = 12))
    }

    private fun updateCounter() {
        val length = draft.label.length
        counter?.text = "$length / ${StudioRules.LABEL_MAX} karakter" + if (draft.label.isBlank()) " · ad boş olamaz" else ""
        counter?.setTextColor(if (draft.label.isBlank()) DeckColors.coral else DeckColors.muted)
    }

    private fun renderAction() {
        val kinds = EDITABLE_KINDS.toMutableList()
        // Sequence / legacy app / unknown kinds are shown as a read-only selected chip; they are not created on the phone.
        if (draft.action.kind !in kinds) kinds.add(0, draft.action.kind)
        val chips = style.horizontal()
        kinds.forEach { kind ->
            val readOnly = kind !in EDITABLE_KINDS
            chips.addView(StudioUi.chip(style, StudioText.kindName(kind), draft.action.kind == kind) { if (!readOnly) changeKind(kind) },
                LinearLayout.LayoutParams(WRAP, style.dp(48)).apply { rightMargin = style.dp(6) })
        }
        tabBody.addView(HorizontalScrollView(activity).apply { isHorizontalScrollBarEnabled = false; addView(chips) }, LinearLayout.LayoutParams(MATCH, WRAP))
        val panel = style.vertical().apply { setPadding(0, style.dp(8), 0, 0) }
        tabBody.addView(panel, LinearLayout.LayoutParams(MATCH, WRAP))
        when (draft.action.kind) {
            "app" -> renderApp(panel)
            "url" -> renderTextTarget(panel, "Web adresi", "https://ornek.com", InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI,
                "Yalnız http/https adresleri. Tarayıcı bilgisayarda açılır.")
            "folder", "hotkey" -> {
                panel.addView(style.para(StudioText.describe(draft.action, state.catalog), 14f, Color.WHITE, bold = true))
                panel.addView(StudioUi.windowsHint(style, "Bu atama Windows Studio'da tanımlanır. Telefonda adını, simgesini ve rengini değiştirebilirsin."))
            }
            "media" -> renderMedia(panel)
            "screenshot" -> panel.addView(style.para("Bilgisayarda ekran görüntüsü komutunu çalıştırır.", 14f))
            "memoryClean" -> panel.addView(style.para("Bilgisayarda RAM temizliğini başlatır. Ölçülen sonuç gösterilir; iki temizleme arasında 30 saniye beklenir.", 14f))
            "sequence" -> renderSequence(panel)
            "legacyApp" -> {
                panel.addView(style.para("Eski sürümden aktarılan uygulama: ${StudioText.describe(draft.action, state.catalog)}", 14f, Color.WHITE, bold = true))
                panel.addView(style.note("Çalışmaya devam eder. Değiştirmek için Uygulama'yı seçip listeden gerçek uygulamayı işaretle."))
            }
            "none" -> panel.addView(style.para("Tuş atanmamış. Dokununca bu düzenleyici açılır; bir eylem seç.", 14f, DeckColors.muted))
            else -> panel.addView(style.para("Bu eylem türü telefonda gösterilemiyor. Windows Studio ile düzenle.", 14f, StudioPalette.amber))
        }
    }

    private fun changeKind(kind: String) {
        if (kind == draft.action.kind) return
        changeAction(if (kind == "media") StudioAction("media", "playPause") else StudioAction(kind))
        appQuery = ""
        renderTab()
    }

    /** Applies an action and keeps an automatic label in sync unless the user typed a custom one. */
    private fun changeAction(action: StudioAction) {
        val previous = StudioText.suggestedLabel(draft.action, state.catalog)
        val automatic = draft.label.isBlank() || draft.label == previous || draft.label == "Yeni tuş"
        draft = draft.copy(action = action, label = if (automatic) StudioText.suggestedLabel(action, state.catalog) else draft.label)
        clearError(); updatePreview(); updateStatus()
    }

    private fun clearError() { if (noteView.currentTextColor == DeckColors.coral) noteView.text = "" }

    private fun renderTextTarget(panel: LinearLayout, title: String, hint: String, input: Int, help: String) {
        panel.addView(StudioUi.section(style, title))
        val field = style.field(hint, StudioRules.TARGET_MAX).apply { inputType = input; setText(draft.action.target); setSelection(text.length) }
        val check = style.note("")
        validation = check
        fun validate() {
            val error = if (draft.action.target.isBlank()) null else StudioRules.actionError(draft.action, strict = true)
            check.text = error ?: if (draft.action.target.isBlank()) help else "Geçerli."
            check.setTextColor(if (error != null) DeckColors.coral else DeckColors.muted)
        }
        field.addTextChangedListener(StudioUi.watcher { text -> changeAction(draft.action.copy(target = text.trim())); validate() })
        panel.addView(field, LinearLayout.LayoutParams(MATCH, WRAP))
        panel.addView(check)
        validate()
        if (draft.action.target.isNotBlank()) panel.addView(style.note(help))
    }

    private fun renderHotkey(panel: LinearLayout) {
        panel.addView(StudioUi.section(style, "Klavye kısayolu"))
        val field = style.field("Ctrl+Shift+S", 64).apply {
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS; setText(draft.action.target); setSelection(text.length)
        }
        val check = style.note("")
        fun validate() {
            val error = if (draft.action.target.isBlank()) "Değiştiriciler ve tek bir tuş: Ctrl, Alt, Shift, Win + harf, rakam, F1–F24 veya Enter, Tab, Esc…" else StudioRules.hotkeyError(draft.action.target)
            check.text = error ?: "Geçerli kısayol."
            check.setTextColor(if (error != null && draft.action.target.isNotBlank()) DeckColors.coral else DeckColors.muted)
        }
        field.addTextChangedListener(StudioUi.watcher { text -> changeAction(draft.action.copy(target = text.trim())); validate() })
        panel.addView(field, LinearLayout.LayoutParams(MATCH, WRAP))
        panel.addView(check)
        val presets = style.horizontal()
        listOf("Ctrl+C", "Ctrl+V", "Ctrl+Z", "Alt+Tab", "Win+D", "Win+Shift+S", "Ctrl+Shift+Esc").forEach { preset ->
            presets.addView(StudioUi.chip(style, preset, draft.action.target.equals(preset, true)) { field.setText(preset); field.setSelection(field.text.length) },
                LinearLayout.LayoutParams(WRAP, style.dp(48)).apply { rightMargin = style.dp(6) })
        }
        panel.addView(HorizontalScrollView(activity).apply { isHorizontalScrollBarEnabled = false; addView(presets) }, style.lp(MATCH, WRAP, top = 6))
        validate()
    }

    private fun renderMedia(panel: LinearLayout) {
        panel.addView(StudioUi.section(style, "Medya komutu"))
        val cells = StudioRules.MEDIA.map { target ->
            ChoiceCell(activity, style, StudioPalette.panelHigh).apply {
                val content = style.vertical().apply { gravity = Gravity.CENTER }
                content.addView(StudioGlyph(activity, StudioIcons.forAction(StudioAction("media", target))), LinearLayout.LayoutParams(style.dp(22), style.dp(22)))
                content.addView(style.text(StudioText.mediaName(target), 11f, Color.WHITE, bold = true, maxLines = 2, fixed = true).apply { gravity = Gravity.CENTER })
                addView(content, FrameLayout.LayoutParams(MATCH, MATCH))
                setChoice(StudioText.mediaName(target), draft.action.target == target)
                setOnClickListener { changeAction(StudioAction("media", target)); renderTab() }
            }
        }
        panel.addView(style.grid(cells, 4, style.dp(64)))
    }

    private fun renderSequence(panel: LinearLayout) {
        panel.addView(StudioUi.section(style, "Çoklu eylem · ${draft.action.steps.size} adım"))
        val card = style.card()
        draft.action.steps.forEachIndexed { index, step ->
            card.addView(style.valueRow("${index + 1}. ${StudioText.kindName(step.kind)}", StudioText.describe(step, state.catalog)))
        }
        panel.addView(card, LinearLayout.LayoutParams(MATCH, WRAP))
        panel.addView(StudioUi.windowsHint(style, "Çoklu eylemler Windows Studio ile düzenlenir. Burada başka bir eylem seçersen bu taslakta adımlar değiştirilir."), style.lp(MATCH, WRAP, top = 8))
    }

    private fun renderApp(panel: LinearLayout) {
        panel.addView(StudioUi.section(style, "Uygulama seç"))
        val field = style.field("Uygulama ara", 60).apply { setText(appQuery); setSelection(text.length) }
        field.addTextChangedListener(StudioUi.watcher { text -> appQuery = text; renderAppResults() })
        panel.addView(field, LinearLayout.LayoutParams(MATCH, WRAP))
        val results = style.vertical()
        appResults = results
        panel.addView(results, style.lp(MATCH, WRAP, top = 6))
        panel.addView(style.note("Seçmek uygulamayı başlatmaz. Listede yoksa Windows Studio'da taşınabilir uygulama olarak ekleyebilirsin."), style.lp(MATCH, WRAP, top = 6))
        if (!state.catalog.loaded && !state.catalog.loading) host.loadCatalog(false)
        renderAppResults()
    }

    private fun renderAppResults() {
        val results = appResults ?: return
        val catalog = state.catalog
        catalogSeen = catalog
        results.removeAllViews()
        val selectedId = draft.action.target.takeIf { draft.action.kind == "app" && it.isNotEmpty() }
        if (selectedId != null) {
            val app = catalog.byId[selectedId]
            results.addView(appRow(selectedId, app?.name ?: if (catalog.loaded) "Bu uygulama artık bulunamıyor" else "Seçili uygulama",
                app?.kindLabel ?: if (catalog.loaded) "Windows'ta kaldırılmış veya taşınmış olabilir" else "Liste yüklenince doğrulanır", true))
        }
        when {
            !catalog.loaded && catalog.loading -> results.addView(style.para("Uygulamalar yükleniyor…", 14f, DeckColors.muted))
            !catalog.loaded && catalog.error != null -> {
                results.addView(style.para("Uygulama listesi alınamadı: ${catalog.error}", 14f, DeckColors.coral))
                results.addView(style.button("Tekrar dene") { host.loadCatalog(true) }, LinearLayout.LayoutParams(style.dp(160), style.dp(48)))
            }
            !catalog.loaded && !state.connected -> results.addView(style.para("Uygulama listesi için USB bağlantısı gerekli. Taslağın korunur.", 14f, StudioPalette.amber))
            !catalog.loaded -> results.addView(style.para("Uygulama listesi bekleniyor…", 14f, DeckColors.muted))
            catalog.items.isEmpty() -> results.addView(style.para("Windows'ta uygulama bulunamadı. Windows Studio'da listeyi yenileyebilirsin.", 14f, DeckColors.muted))
            else -> {
                val query = appQuery.trim().lowercase(Locale("tr", "TR"))
                val matches = catalog.items.asSequence().filter { query.isEmpty() || it.search.contains(query) }.filter { it.id != selectedId }.take(41).toList()
                if (matches.isEmpty()) results.addView(style.para("“${appQuery.trim()}” için sonuç yok.", 14f, DeckColors.muted))
                matches.take(40).forEach { app -> results.addView(appRow(app.id, app.name, app.kindLabel, false)) }
                if (matches.size > 40) results.addView(style.note("İlk 40 sonuç gösteriliyor; aramayı daralt."))
            }
        }
    }

    private fun appRow(id: String, name: String, detail: String, selected: Boolean): View = style.horizontal().apply {
        minimumHeight = style.dp(52); isClickable = true; isFocusable = true
        background = style.pressable(if (selected) StudioPalette.panelHigh else StudioPalette.panel, if (selected) DeckColors.mint else null, 12, 2)
        setPadding(style.dp(10), style.dp(4), style.dp(10), style.dp(4))
        addView(StudioAppIcon(activity, host.icons, id), LinearLayout.LayoutParams(style.dp(32), style.dp(32)))
        val texts = style.vertical().apply { setPadding(style.dp(10), 0, style.dp(6), 0) }
        texts.addView(style.text(name, 15f, Color.WHITE, bold = true, maxLines = 1))
        texts.addView(style.text(detail, 12f, DeckColors.muted, maxLines = 1))
        addView(texts, LinearLayout.LayoutParams(0, WRAP, 1f))
        addView(SheetGlyph(activity, if (selected) "radioOn" else "radio", if (selected) DeckColors.mint else DeckColors.muted), LinearLayout.LayoutParams(style.dp(20), style.dp(20)))
        contentDescription = "$name, $detail" + if (selected) ", seçili" else ""
        setOnClickListener { if (!selected) { changeAction(StudioAction("app", id)); renderAppResults() } }
        layoutParams = LinearLayout.LayoutParams(MATCH, WRAP).apply { bottomMargin = style.dp(4) }
    }

    private fun renderIcons() {
        tabBody.addView(StudioUi.section(style, "Simge"))
        val options = LinkedHashSet<String>()
        if (draft.icon.startsWith("asset:")) options.add(draft.icon)
        if (original.icon.startsWith("asset:")) options.add(original.icon)
        options.addAll(StudioRules.ICONS)
        val cells = options.map { icon ->
            ChoiceCell(activity, style, StudioPalette.panelHigh).apply {
                val content = style.vertical().apply { gravity = Gravity.CENTER }
                val graphic: View = when {
                    icon.startsWith("asset:") -> StudioAppIcon(activity, host.icons, icon.substring(6))
                    icon == "auto" && draft.action.kind == "app" -> StudioAppIcon(activity, host.icons, draft.action.target.takeIf { StudioRules.isId(it) })
                    icon == "auto" -> StudioGlyph(activity, StudioIcons.forAction(draft.action))
                    else -> StudioGlyph(activity, icon)
                }
                content.addView(graphic, LinearLayout.LayoutParams(style.dp(24), style.dp(24)))
                content.addView(style.text(StudioIcons.title(icon), 10f, Color.WHITE, maxLines = 1, fixed = true).apply { gravity = Gravity.CENTER })
                addView(content, FrameLayout.LayoutParams(MATCH, MATCH))
                setChoice(StudioIcons.title(icon), draft.icon == icon)
                setOnClickListener { draft = draft.copy(icon = icon); updatePreview(); updateStatus(); renderTab() }
            }
        }
        tabBody.addView(style.grid(cells, 6, style.dp(60)))
        tabBody.addView(style.note("Otomatik: uygulama tuşlarında Windows'taki gerçek uygulama simgesi, diğerlerinde eyleme uygun simge kullanılır."), style.lp(MATCH, WRAP, top = 6))
    }

    private fun renderColors() {
        tabBody.addView(StudioUi.section(style, "Renk"))
        val cells = StudioRules.COLORS.map { color ->
            ChoiceCell(activity, style, StudioPalette.fill(color), if (color == "mint") Color.WHITE else DeckColors.mint).apply {
                addView(style.text(StudioPalette.title(color), 12f, StudioPalette.ink(color), bold = true, maxLines = 1, fixed = true).apply { gravity = Gravity.CENTER },
                    FrameLayout.LayoutParams(MATCH, MATCH))
                setChoice(StudioPalette.title(color), draft.color == color)
                setOnClickListener { draft = draft.copy(color = color); updatePreview(); updateStatus(); renderTab() }
            }
        }
        tabBody.addView(style.grid(cells, 3, style.dp(56)))
        tabBody.addView(style.note("Mor ve kehribar yeni Studio renkleridir; nane ve kehribar tuşlarda koyu yazı kullanılır."), style.lp(MATCH, WRAP, top = 6))
    }

    // --- Save / conflict / close ---

    private fun save() {
        if (saving) return
        sheet.hideKeyboard()
        val label = draft.label.trim()
        StudioRules.textError(label, StudioRules.LABEL_MAX, "Tuş adı")?.let { show(it, DeckColors.coral); tab = 0; tabs.select(0); return }
        StudioRules.actionError(draft.action, strict = true)?.let { show(it, DeckColors.coral); if (tab != 1) { tab = 1; tabs.select(1) }; return }
        if (!state.connected) { updateStatus(); return }
        if (conflict != null || baseStale) { updateStatus(); return }
        commit(base.withTile(page.id, draft.copy(label = label)))
    }

    private fun commit(candidate: StudioWorkspace) {
        saving = true; updateStatus()
        host.saveWorkspace(base, candidate) { result ->
            saving = false
            when (result) {
                is StudioSaveResult.Saved -> { sheet.dismiss(); return@saveWorkspace }
                is StudioSaveResult.Conflict -> conflict = result.message
                else -> show(result.message, DeckColors.coral)
            }
            updateStatus()
        }
    }

    private fun reload() {
        val current = state.workspace
        if (current != null && current.revision != base.revision) {
            // Explicit user choice: the draft is discarded and the editor reopens on the host's current tile.
            sheet.dismiss()
            if (!isNew) host.openEditor(original.id)
        } else {
            host.reloadWorkspace()
            show("Güncel sürüm isteniyor… Gelince bu düğmeye tekrar bas.", DeckColors.muted)
        }
    }

    private fun confirmRemove() {
        if (!state.connected) { updateStatus(); return }
        if (conflict != null || baseStale) { updateStatus(); return }
        StudioUi.confirm(host, "Tuş kaldırılsın mı?", "“${original.label}” bu sayfadan kaldırılır. Windows Studio'da yeniden eklenebilir.", "Kaldır", Tone.DANGER) {
            commit(base.withoutTile(page.id, original.id))
        }
    }

    private fun attemptClose() { if (dirty && !saving) confirmDiscard() else sheet.dismiss() }

    private fun confirmDiscard() {
        StudioUi.confirm(host, "Kaydedilmemiş taslak", "Bu tuştaki değişiklikler kaydedilmedi. Taslak silinsin mi?", "Taslağı sil", Tone.DANGER) { sheet.dismiss() }
    }

    private companion object {
        val EDITABLE_KINDS = listOf("app", "url", "media", "screenshot", "memoryClean", "none")
    }
}

// --- Profile / page chooser --------------------------------------------------------------------------------------

internal class StudioProfileSheet(private val host: StudioHost, private var profileId: String, private val pageId: String) : StudioLive {
    val sheet = DeckSheet(host.activity, "Profil ve sayfa", "Seçim yalnız bu telefonda saklanır")
    private val style = sheet.style
    private val profiles = style.vertical().apply { setPadding(style.dp(10), style.dp(8), style.dp(6), style.dp(12)) }
    private val pages = style.vertical().apply { setPadding(style.dp(6), style.dp(8), style.dp(10), style.dp(12)) }
    private var revision = -1L

    init {
        val body = style.horizontal().apply { gravity = Gravity.TOP }
        body.addView(ScrollView(host.activity).apply { addView(profiles) }, LinearLayout.LayoutParams(style.dp(200), MATCH))
        body.addView(ScrollView(host.activity).apply { addView(pages) }, LinearLayout.LayoutParams(0, MATCH, 1f))
        sheet.setContent(body)
    }

    override fun refresh(state: StudioState) {
        val workspace = state.workspace
        if (workspace == null) {
            profiles.removeAllViews(); pages.removeAllViews()
            pages.addView(style.para("Profil henüz yüklenmedi. USB bağlantısı kurulunca Windows'taki profiller görünür.", 14f, DeckColors.muted))
            return
        }
        if (workspace.revision == revision) return
        revision = workspace.revision
        render(workspace)
    }

    private fun render(workspace: StudioWorkspace) {
        if (workspace.profile(profileId) == null) profileId = workspace.profiles.first().id
        profiles.removeAllViews(); pages.removeAllViews()
        profiles.addView(StudioUi.section(style, "Profiller · ${workspace.profiles.size}"))
        workspace.profiles.forEach { profile ->
            val shown = profile.id == profileId
            val row = style.horizontal().apply {
                minimumHeight = style.dp(52); isClickable = true; isFocusable = true
                background = style.pressable(if (shown) StudioPalette.panelHigh else StudioPalette.panel, if (shown) DeckColors.mint else null, 12, 2)
                setPadding(style.dp(10), style.dp(4), style.dp(10), style.dp(4))
                addView(StudioGlyph(context, "layers", if (shown) DeckColors.mint else DeckColors.muted), LinearLayout.LayoutParams(style.dp(20), style.dp(20)))
                val texts = style.vertical().apply { setPadding(style.dp(10), 0, 0, 0) }
                texts.addView(style.text(profile.name, 15f, Color.WHITE, bold = true, maxLines = 1))
                texts.addView(style.text("${profile.pages.size} sayfa", 12f, DeckColors.muted, maxLines = 1))
                addView(texts, LinearLayout.LayoutParams(0, WRAP, 1f))
                contentDescription = "${profile.name}, ${profile.pages.size} sayfa" + if (shown) ", gösteriliyor" else ""
                setOnClickListener { profileId = profile.id; render(workspace) }
            }
            profiles.addView(row, LinearLayout.LayoutParams(MATCH, WRAP).apply { bottomMargin = style.dp(6) })
        }
        val profile = workspace.profile(profileId) ?: return
        pages.addView(StudioUi.section(style, "${profile.name} · sayfalar"))
        val cells = profile.pages.mapIndexed { index, page ->
            ChoiceCell(host.activity, style, StudioPalette.panel).apply {
                val content = style.vertical().apply { setPadding(style.dp(8), style.dp(8), style.dp(8), style.dp(6)) }
                content.addView(StudioPageThumb(context, page), LinearLayout.LayoutParams(MATCH, 0, 1f))
                content.addView(style.text("${index + 1}. ${page.name}", 13f, Color.WHITE, bold = true, maxLines = 1, fixed = true), style.lp(MATCH, WRAP, top = 4))
                content.addView(style.text("${page.tiles.size} tuş", 11f, DeckColors.muted, maxLines = 1, fixed = true))
                addView(content, FrameLayout.LayoutParams(MATCH, MATCH))
                setChoice("${page.name}, ${page.tiles.size} tuş", page.id == pageId)
                setOnClickListener { host.selectPage(profile.id, page.id); sheet.dismiss() }
            }
        }
        pages.addView(style.grid(cells, 3, style.dp(112)))
        pages.addView(StudioUi.windowsHint(style, "Profil veya sayfa eklemek, adlandırmak, çoğaltmak ve sıralamak için Windows Studio ile düzenle."), style.lp(MATCH, WRAP, top = 8))
    }
}

// --- Audio and media ---------------------------------------------------------------------------------------------

internal class StudioAudioSheet(private val host: StudioHost) : StudioLive {
    val sheet = DeckSheet(host.activity, "Ses ve medya", "Windows'tan okunan gerçek durum")
    private val style = sheet.style
    private var state: StudioState = host.state()
    private val volumeText = style.text("—", 34f, Color.WHITE, bold = true, maxLines = 1, fixed = true)
    private val volumeNote = style.note("")
    private val seek = SeekBar(host.activity)
    private var dragging = false
    private var holdUntil = 0L
    private val muteButton = style.button("Sessiz") { toggleMute() }
    private val micButton = style.button("Mikrofon") { toggleMic() }
    private val outputs = style.vertical()
    private var outputSignature = ""
    private val mediaTitle = style.text("", 16f, Color.WHITE, bold = true, maxLines = 2)
    private val mediaArtist = style.text("", 13f, DeckColors.muted, maxLines = 1)
    private val mediaApp = style.note("")
    private val playGlyph = StudioGlyph(host.activity, "playOnly")
    private val mediaButtons = style.horizontal()
    private val feedback = style.para("", 13f, DeckColors.muted)
    private val keySend = Runnable { sendVolume(seek.progress) }
    private val spotifyOpen = style.button("Spotify'ı aç", Tone.NEUTRAL) { sheet.dismiss(); host.openAppPage("spotify") }.apply { visibility = View.GONE }

    init {
        val body = style.horizontal().apply { gravity = Gravity.TOP }
        val left = style.vertical().apply { setPadding(style.dp(12), style.dp(8), style.dp(8), style.dp(12)) }
        val volumeCard = style.card()
        volumeCard.addView(StudioUi.section(style, "Çıkış ses düzeyi"))
        volumeCard.addView(volumeText)
        seek.max = 100
        seek.progressTintList = ColorStateList.valueOf(DeckColors.mint)
        seek.thumbTintList = ColorStateList.valueOf(Color.WHITE)
        seek.progressBackgroundTintList = ColorStateList.valueOf(StudioPalette.line)
        seek.contentDescription = "Ses düzeyi"
        seek.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(bar: SeekBar, value: Int, fromUser: Boolean) {
                if (!fromUser) return
                volumeText.text = "$value%"
                // Keyboard/D-pad changes have no tracking callbacks; send once the keys settle.
                if (!dragging) { seek.removeCallbacks(keySend); seek.postDelayed(keySend, 600) }
            }
            override fun onStartTrackingTouch(bar: SeekBar) { dragging = true; seek.removeCallbacks(keySend) }
            override fun onStopTrackingTouch(bar: SeekBar) { dragging = false; sendVolume(bar.progress) }
        })
        volumeCard.addView(seek, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        volumeCard.addView(volumeNote)
        val toggles = style.horizontal()
        toggles.addView(muteButton, LinearLayout.LayoutParams(0, style.dp(48), 1f).apply { rightMargin = style.dp(8) })
        toggles.addView(micButton, LinearLayout.LayoutParams(0, style.dp(48), 1f))
        volumeCard.addView(toggles, style.lp(MATCH, WRAP, top = 6))
        left.addView(volumeCard, LinearLayout.LayoutParams(MATCH, WRAP))
        left.addView(feedback, style.lp(MATCH, WRAP, top = 6))
        body.addView(ScrollView(host.activity).apply { addView(left) }, LinearLayout.LayoutParams(0, MATCH, 1f))

        val right = style.vertical().apply { setPadding(style.dp(8), style.dp(8), style.dp(12), style.dp(12)) }
        val mediaCard = style.card()
        mediaCard.addView(StudioUi.section(style, "Şimdi çalan"))
        mediaCard.addView(mediaTitle); mediaCard.addView(mediaArtist); mediaCard.addView(mediaApp)
        mediaButtons.addView(StudioUi.glyphCell(style, "previous", "Önceki parça") { media("previous", "Önceki parça") }, LinearLayout.LayoutParams(0, style.dp(52), 1f).apply { rightMargin = style.dp(6) })
        val play = FrameLayout(host.activity).apply {
            contentDescription = "Oynat / Duraklat"; isClickable = true; isFocusable = true
            background = style.pressable(DeckColors.blue, null, 14)
            addView(playGlyph, FrameLayout.LayoutParams(style.dp(24), style.dp(24), Gravity.CENTER))
            setOnClickListener { media("playPause", "Oynat / Duraklat") }
        }
        mediaButtons.addView(play, LinearLayout.LayoutParams(0, style.dp(52), 1.3f).apply { rightMargin = style.dp(6) })
        mediaButtons.addView(StudioUi.glyphCell(style, "next", "Sonraki parça") { media("next", "Sonraki parça") }, LinearLayout.LayoutParams(0, style.dp(52), 1f))
        mediaCard.addView(mediaButtons, style.lp(MATCH, WRAP, top = 8))
        mediaCard.addView(spotifyOpen, style.lp(MATCH, style.dp(48), top = 8))
        right.addView(mediaCard, LinearLayout.LayoutParams(MATCH, WRAP))
        right.addView(StudioUi.section(style, "Çıkış aygıtı"), style.lp(MATCH, WRAP, top = 8))
        right.addView(outputs, LinearLayout.LayoutParams(MATCH, WRAP))
        body.addView(ScrollView(host.activity).apply { addView(right) }, LinearLayout.LayoutParams(0, MATCH, 1f))
        sheet.setContent(body)
        sheet.onDismiss { seek.removeCallbacks(keySend) }
    }

    override fun refresh(state: StudioState) {
        this.state = state
        val audio = state.status?.audio.takeIf { state.connected }
        val media = state.status?.media.takeIf { state.connected }
        spotifyOpen.visibility = if (state.connected && state.status?.spotify == true) View.VISIBLE else View.GONE
        val volume = audio?.volume
        if (!dragging && SystemClock.elapsedRealtime() > holdUntil) {
            if (volume != null) { seek.progress = Math.round(volume).toInt(); volumeText.text = "${Math.round(volume)}%" } else volumeText.text = "—"
        }
        seek.isEnabled = volume != null && state.canCommand
        seek.alpha = if (seek.isEnabled) 1f else 0.45f
        volumeNote.text = when {
            !state.connected -> "USB bağlı değil · ses durumu bilinmiyor."
            audio == null -> "Bu Windows sürümü ses durumunu bildirmiyor."
            volume == null -> "Ses düzeyi okunamıyor" + (audio.error?.let { ": $it" } ?: ".")
            state.editMode -> "Düzenleme modundayken komut gönderilmez."
            else -> "Bırakınca bilgisayara gönderilir." + if (audio.muted == true) " Ses şu an kapalı." else ""
        }
        val muted = audio?.muted
        muteButton.text = when (muted) { true -> "Sesi aç"; false -> "Sessize al"; null -> "Sessiz · bilinmiyor" }
        muteButton.isEnabled = muted != null && state.canCommand
        muteButton.contentDescription = when (muted) { true -> "Ses kapalı. Açmak için dokun"; false -> "Ses açık. Kapatmak için dokun"; null -> "Sessiz durumu okunamıyor" }
        val mic = audio?.microphoneMuted
        micButton.text = when (mic) { true -> "Mikrofonu aç"; false -> "Mikrofonu kapat"; null -> "Mikrofon · bilinmiyor" }
        micButton.isEnabled = mic != null && state.canCommand
        micButton.contentDescription = when (mic) { true -> "Mikrofon kapalı. Açmak için dokun"; false -> "Mikrofon açık. Kapatmak için dokun"; null -> "Mikrofon durumu okunamıyor" }
        renderOutputs(audio, state)
        when {
            !state.connected -> { mediaTitle.text = "Bağlantı yok"; mediaArtist.text = ""; mediaApp.text = "USB bağlanınca medya durumu görünür." }
            media == null -> { mediaTitle.text = "Medya bilgisi yok"; mediaArtist.text = ""; mediaApp.text = "Bu Windows sürümü medya durumunu bildirmiyor." }
            !media.available -> { mediaTitle.text = "Desteklenen medya oturumu yok"; mediaArtist.text = ""; mediaApp.text = media.error ?: "Bir oynatıcı başlatınca burada görünür." }
            else -> {
                mediaTitle.text = media.title ?: "Başlık bildirilmedi"
                mediaArtist.text = media.artist ?: ""
                mediaApp.text = listOfNotNull(media.application, if (media.playing) "çalıyor" else "duraklatıldı", media.error).joinToString(" · ")
            }
        }
        playGlyph.kind = if (media?.available == true && media.playing) "pause" else "playOnly"
        val mediaEnabled = state.canCommand
        for (i in 0 until mediaButtons.childCount) mediaButtons.getChildAt(i).apply { isEnabled = mediaEnabled; alpha = if (mediaEnabled) 1f else 0.45f }
    }

    private fun renderOutputs(audio: StudioAudio?, state: StudioState) {
        val signature = (audio?.outputs?.joinToString("|") { it.id + it.isDefault } ?: "none") + state.canCommand + state.connected
        if (signature == outputSignature) return
        outputSignature = signature
        outputs.removeAllViews()
        when {
            !state.connected -> outputs.addView(style.note("USB bağlı değil."))
            audio == null || audio.outputs.isEmpty() -> outputs.addView(style.note("Çıkış aygıtı listesi bildirilmedi."))
            else -> audio.outputs.forEach { device ->
                val row = style.horizontal().apply {
                    minimumHeight = style.dp(48); isClickable = true; isFocusable = true
                    background = style.pressable(if (device.isDefault) StudioPalette.panelHigh else StudioPalette.panel, if (device.isDefault) DeckColors.mint else null, 12, 2)
                    setPadding(style.dp(10), 0, style.dp(10), 0)
                    addView(SheetGlyph(context, if (device.isDefault) "radioOn" else "radio", if (device.isDefault) DeckColors.mint else DeckColors.muted), LinearLayout.LayoutParams(style.dp(18), style.dp(18)))
                    addView(style.text(device.name, 14f, Color.WHITE, bold = device.isDefault, maxLines = 2).apply { setPadding(style.dp(10), 0, 0, 0) }, LinearLayout.LayoutParams(0, WRAP, 1f))
                    contentDescription = device.name + if (device.isDefault) ", varsayılan" else ""
                    isEnabled = state.canCommand || device.isDefault
                    setOnClickListener {
                        if (!device.isDefault) host.system("output", JSONObject().put("deviceId", device.id), "Çıkış: ${device.name}") { report(it) }
                    }
                }
                outputs.addView(row, LinearLayout.LayoutParams(MATCH, WRAP).apply { bottomMargin = style.dp(4) })
            }
        }
    }

    private fun sendVolume(value: Int) {
        val target = value.coerceIn(0, 100)
        val sent = host.system("volume", JSONObject().put("value", target), "Ses düzeyi %$target") { outcome ->
            holdUntil = if (outcome.kind == StudioOutcomeKind.SUCCESS) SystemClock.elapsedRealtime() + 2500 else 0L
            report(outcome); refresh(host.state())
        }
        if (!sent) { holdUntil = 0L; refresh(host.state()) }
    }

    private fun toggleMute() {
        val muted = state.status?.audio?.muted ?: return
        host.system("mute", JSONObject().put("enabled", !muted), if (muted) "Sesi aç" else "Sessize al") { report(it) }
    }

    private fun toggleMic() {
        val muted = state.status?.audio?.microphoneMuted ?: return
        // "enabled" is the requested mute state, matching AudioService.SetMicrophoneMute(bool mute).
        host.system("microphone", JSONObject().put("enabled", !muted), if (muted) "Mikrofonu aç" else "Mikrofonu kapat") { report(it) }
    }

    private fun media(command: String, label: String) {
        host.system("media", JSONObject().put("command", command), label) { report(it) }
    }

    private fun report(outcome: StudioOutcome) {
        feedback.text = outcome.message
        feedback.setTextColor(StudioUi.outcomeColor(outcome.kind))
    }
}

// --- Sensors with real history -----------------------------------------------------------------------------------

internal class StudioSensorsSheet(private val host: StudioHost, initialTab: Int) : StudioLive {
    val sheet = DeckSheet(host.activity, "Sensörler", "Anlık değerler ve bilgisayarın kaydettiği son ölçümler")
    private val style = sheet.style
    private val content = style.vertical().apply { setPadding(style.dp(4), style.dp(8), style.dp(4), style.dp(12)) }
    private var tab = initialTab.coerceIn(0, 2)
    private var last: StudioState? = null
    private val tabs = TabBar(host.activity, style, listOf("CPU", "GPU", "RAM")) { index -> tab = index; last?.let { refresh(it) } }

    init {
        val page = style.vertical().apply { setPadding(style.dp(8), style.dp(6), style.dp(8), 0) }
        page.addView(tabs, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        page.addView(ScrollView(host.activity).apply { addView(content) }, LinearLayout.LayoutParams(MATCH, 0, 1f))
        sheet.setContent(page)
        tabs.select(tab, notify = false)
    }

    override fun refresh(state: StudioState) {
        last = state
        content.removeAllViews()
        val status = state.status.takeIf { state.connected }
        val fresh = status != null && state.telemetryFresh
        val raw = status?.raw.takeIf { fresh }
        val all = SensorMath.sensors(raw)
        val name = listOf("CPU", "GPU", "RAM")[tab]
        val load = raw?.let { when (tab) { 0 -> SensorMath.cpuLoad(it); 1 -> SensorMath.gpuLoad(all); else -> SensorMath.memoryLoad(it) } }
        val temperature = if (tab == 2) null else SensorMath.primaryTemperature(all, if (tab == 0) "Cpu" else "Gpu")

        val summary = style.horizontal().apply { gravity = Gravity.TOP }
        summary.addView(TelemetryViews.metric(style, "$name yükü", load?.let { "${SensorMath.format(it)}%" } ?: "—",
            when { !state.connected -> "Bağlantı yok"; !fresh -> "Veri eski"; load == null -> "Bu bilgisayar bildirmiyor"; else -> "Anlık ölçüm" }),
            LinearLayout.LayoutParams(0, WRAP, 1f).apply { rightMargin = style.dp(8) })
        if (tab != 2) summary.addView(TelemetryViews.metric(style, "$name sıcaklığı", temperature?.let { "${SensorMath.format(it)} °C" } ?: "—",
            SensorMath.temperatureCaption(all, if (tab == 0) "Cpu" else "Gpu")), LinearLayout.LayoutParams(0, WRAP, 1f).apply { rightMargin = style.dp(8) })
        else summary.addView(style.button("Bellek ve temizleme") { host.openMemory() }, LinearLayout.LayoutParams(0, style.dp(48), 1f).apply { rightMargin = style.dp(8) })
        val freshness = style.vertical()
        freshness.addView(style.text(when {
            !state.connected -> "Bağlantı yok · ${state.issue.brief}"
            !fresh -> "Son ölçüm ${state.ageSeconds()} sn önce · eski"
            else -> "Son ölçüm ${state.ageSeconds()} sn önce · ${status?.computer?.ifBlank { "bilgisayar" }}"
        }, 12f, if (fresh) DeckColors.muted else DeckColors.coral, maxLines = 3))
        if (status?.sensorElevated == false) freshness.addView(style.note("Sensör yardımcısı çalışmıyor; bazı sıcaklıklar okunamayabilir."))
        summary.addView(freshness, LinearLayout.LayoutParams(0, WRAP, 1f))
        content.addView(summary, LinearLayout.LayoutParams(MATCH, WRAP))

        val history = status?.history ?: emptyList()
        val overlay = when { !state.connected -> "Bağlantı yok"; !fresh -> "Veri eski · yenilenmesi bekleniyor"; else -> null }
        val (leftLabel, rightLabel) = axisLabels(history, status, fresh)
        val loadSeries = history.map { when (tab) { 0 -> it.cpuLoad; 1 -> it.gpuLoad; else -> it.memoryLoad } }
        content.addView(StudioLineChart(host.activity).apply {
            set(listOf(StudioChartSeries("$name yükü", if (tab == 2) StudioPalette.purple else DeckColors.mint, loadSeries)), 100.0, "%", leftLabel, rightLabel, overlay)
        }, style.lp(MATCH, style.dp(132), top = 8))
        if (tab != 2) {
            val temps = history.map { if (tab == 0) it.cpuTemp else it.gpuTemp }
            content.addView(StudioLineChart(host.activity).apply {
                emptyText = "Sıcaklık geçmişi yok (sensör okunamıyor olabilir)"
                set(listOf(StudioChartSeries("Sıcaklık", DeckColors.coral, temps)), null, "°", leftLabel, rightLabel, overlay)
            }, style.lp(MATCH, style.dp(132), top = 8))
        }
        raw?.let { TelemetryViews.warning(style, it) }?.let { content.addView(it, style.lp(MATCH, WRAP, top = 8)) }
        if (raw == null) return
        val rows = if (tab == 2) SensorMath.memoryRows(raw) else all.filter { it.optString("kind").startsWith(if (tab == 0) "Cpu" else "Gpu") && SensorMath.isMeasurement(it) }
        if (rows.isEmpty()) { content.addView(style.para("Bu bilgisayar $name için ayrıntılı sensör bildirmiyor.", 14f, DeckColors.muted), style.lp(MATCH, WRAP, top = 8)); return }
        rows.groupBy { it.optString("hardware").ifBlank { name } }.forEach { (hardware, group) ->
            val card = style.card()
            card.addView(style.text(hardware, 13f, DeckColors.mint, bold = true, maxLines = 2))
            group.sortedWith(compareBy<JSONObject>({ SensorMath.unitOrder(it.optString("unit")) }, { it.optString("name") })).forEach { sensor ->
                card.addView(style.valueRow(sensor.optString("name").ifBlank { "Sensör" }, SensorMath.reading(sensor)))
            }
            content.addView(card, style.lp(MATCH, WRAP, top = 8))
        }
    }

    /** Labels come from real sample timestamps; without them only "en eski / en yeni" is claimed. */
    private fun axisLabels(history: List<StudioSample>, status: StudioStatus?, fresh: Boolean): Pair<String, String> {
        val first = history.firstOrNull()?.atMillis; val last = history.lastOrNull()?.atMillis
        val right = if (fresh) "şimdi" else status?.let { "${it.ageSeconds.coerceAtMost(9999.0).toInt()} sn önce" } ?: ""
        if (first == null || last == null || last <= first) return (if (history.size >= 2) "en eski" else "") to right
        val seconds = (last - first) / 1000
        return (if (seconds >= 120) "−${seconds / 60} dk" else "−$seconds sn") to right
    }
}

/** Reuses the existing memory sheet through the TelemetryState adapter (stale data is never shown as current). */
internal class StudioMemorySheet(host: StudioHost) : StudioLive {
    private val inner = MemorySheet(host.activity) { host.cleanMemory() }
    val sheet: DeckSheet get() = inner.sheet
    override fun refresh(state: StudioState) = inner.refresh(state.telemetry())
}

// --- USB diagnosis -------------------------------------------------------------------------------------------------

internal class StudioUsbSheet(private val host: StudioHost) : StudioLive {
    val sheet = DeckSheet(host.activity, "USB bağlantısı", "Yalnız USB · şifreli · sertifika sabitlenmiş")
    private val style = sheet.style
    private val content = style.vertical().apply { setPadding(0, style.dp(8), 0, style.dp(12)) }

    init {
        val body = style.horizontal().apply { gravity = Gravity.TOP; setPadding(style.dp(12), 0, style.dp(12), 0) }
        body.addView(ScrollView(host.activity).apply { addView(content) }, LinearLayout.LayoutParams(0, MATCH, 1f))
        val side = style.vertical().apply { setPadding(style.dp(12), style.dp(8), 0, style.dp(12)) }
        side.addView(style.button("Şimdi yeniden dene", Tone.PRIMARY) { host.retryNow() }, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        side.addView(style.note("Telefon ayrıca her 2 saniyede kendiliğinden dener."), style.lp(MATCH, WRAP, top = 4))
        side.addView(StudioUi.section(style, "Eşleştirme"), style.lp(MATCH, WRAP, top = 10))
        side.addView(style.note("Eşleştirme geçersizse veya bilgisayar kimliği değiştiyse kullan. Yeni eşleştirme başarılı olana kadar mevcut eşleştirme silinmez."))
        side.addView(style.button("Yeniden eşleştir", Tone.DANGER) { confirmRepair() }, style.lp(MATCH, style.dp(48), top = 6))
        body.addView(ScrollView(host.activity).apply { addView(side) }, LinearLayout.LayoutParams(style.dp(200), MATCH))
        sheet.setContent(body)
    }

    override fun refresh(state: StudioState) {
        content.removeAllViews()
        val ok = state.connected
        val head = style.card()
        val title = when { !state.active -> "● Duraklatıldı"; ok && state.telemetryFresh -> "● Bağlı"; ok -> "● Bağlı · sensör verisi eski"; else -> "● ${state.issue.brief}" }
        head.addView(style.text(title, 20f, if (ok && state.telemetryFresh) DeckColors.mint else if (ok) StudioPalette.amber else DeckColors.coral, bold = true, maxLines = 1))
        if (!ok) head.addView(style.para(state.reason, 14f))
        state.status.takeIf { ok }?.let { status ->
            head.addView(style.valueRow("Bilgisayar", status.computer.ifBlank { "—" }))
            head.addView(style.valueRow("Son veri", "${state.ageSeconds()} sn önce"))
            head.addView(style.valueRow("Sensör yardımcısı", when (status.sensorElevated) { true -> "yetkili, çalışıyor"; false -> "çalışmıyor · sıcaklıklar sınırlı"; null -> "bildirilmedi" }))
        }
        val workspace = state.workspace
        head.addView(style.valueRow("Profil", when {
            workspace == null -> "yüklenmedi"
            state.workspaceFromCache -> "önbellekten · sürüm ${workspace.revision}"
            else -> "Windows ile eşit · sürüm ${workspace.revision}"
        }))
        content.addView(head, LinearLayout.LayoutParams(MATCH, WRAP))
        state.workspaceNote?.let { note ->
            content.addView(style.card().apply {
                background = style.surface(DeckColors.navy, 14, StudioPalette.amber, 1)
                addView(style.text("Profil uyarısı", 13f, StudioPalette.amber, bold = true))
                addView(style.para(note, 14f))
                addView(style.note("Önbellekteki son geçerli profil kullanılıyor. Windows ve telefon sürümlerinin aynı olduğundan emin ol."))
            }, style.lp(MATCH, WRAP, top = 8))
        }
        val next = style.card()
        next.addView(style.text("Sonraki adım", 13f, DeckColors.mint, bold = true))
        next.addView(style.para(if (ok) LinkIssue.NONE.nextStep else state.issue.nextStep, 14f))
        if (!ok) listOf(
            "Telefonu USB kablosuyla bilgisayara tak; USB hata ayıklama izni açık olsun.",
            "Windows'ta Omnex Deck'i aç ve USB bağla düğmesine bas.",
            "Bu ekranda Şimdi yeniden dene'ye bas.",
            "Eşleştirme geçersiz diyorsa Yeniden eşleştir ile yeni kod gir."
        ).forEachIndexed { index, step -> next.addView(style.para("${index + 1}  $step", 13f, DeckColors.muted)) }
        content.addView(next, style.lp(MATCH, WRAP, top = 8))
        state.lastFailure?.let { failure ->
            val card = style.card().apply { background = style.surface(DeckColors.navy, 14, DeckColors.coral, 1) }
            card.addView(style.text("Son komut hatası · ${java.text.DateFormat.getTimeInstance(java.text.DateFormat.MEDIUM).format(java.util.Date(failure.at))}", 13f, DeckColors.coral, bold = true))
            card.addView(style.para("${failure.command}: ${failure.reason}", 14f))
            content.addView(card, style.lp(MATCH, WRAP, top = 8))
        }
    }

    private fun confirmRepair() {
        StudioUi.confirm(host, "Yeniden eşleştirilsin mi?",
            "Eşleştirme ekranı açılır: Windows'ta Bağlantı › Kodu aç ile yeni kod oluştur, telefona gir ve sertifika kimliğini karşılaştır. " +
                "Yeni eşleştirme başarılı olana kadar kayıtlı eşleştirme silinmez; vazgeçersen Studio'ya dönersin.",
            "Eşleştirme ekranını aç", Tone.DANGER) { sheet.dismiss(); host.repair() }
    }
}

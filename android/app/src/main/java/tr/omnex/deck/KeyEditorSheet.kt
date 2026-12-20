package tr.omnex.deck

import android.app.Activity
import android.graphics.Color
import android.text.Editable
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.EditorInfo
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.ScrollView

private const val MAX_LABEL = 22
private val ICON_NAMES = listOf("Uygulama", "Tarayıcı", "Kod", "Müzik", "Ekran", "Oynat / duraklat", "Sessiz", "Ses −", "Ses +", "Bellek")
private val PALETTE_NAMES = listOf("Lacivert", "Elektrik mavisi", "Mercan", "Mint")

internal enum class ActionState { READY, OFFLINE, NOT_ASSIGNED, UNAVAILABLE }
internal class ActionChoice(val id: String, val label: String, val state: ActionState)

/** What the editor needs from the activity. Editing never sends a command; it only reads state and saves locally. */
internal interface KeyEditorHost {
    val activity: Activity
    fun slots(): List<DeckSlot>
    fun profileId(): String
    fun profileName(): String
    fun title(slot: DeckSlot): String
    fun actionChoices(): List<ActionChoice>
    /** Persists the slot; returns false when the profile changed since the editor opened. */
    fun save(profileId: String, position: Int, slot: DeckSlot): Boolean
    fun present(sheet: DeckSheet, live: LiveSheet?)
}

/** Explanation for an action's availability; distinguishes "USB disconnected" from "no EXE assigned in Windows". */
private fun describe(id: String, choice: ActionChoice?): Pair<String, Int> = when {
    id.isEmpty() -> "Tuş boş kalır; dokununca bu düzenleyici açılır." to DeckColors.muted
    choice == null -> "Bu sürümde tanınmayan eylem." to DeckColors.coral
    choice.state == ActionState.READY -> (if (id.startsWith("app")) "Hazır · EXE Windows'ta atanmış" else "Hazır") to DeckColors.mint
    choice.state == ActionState.OFFLINE -> (if (id.startsWith("app")) "USB bağlı değil · EXE durumu bağlanınca görünür" else "USB bağlı değil · bağlanınca kullanılabilir") to DeckColors.muted
    choice.state == ActionState.NOT_ASSIGNED -> "Windows'ta EXE atanmamış · Omnex › Telefon kısayolları" to DeckColors.coral
    else -> "Bilgisayar bu eylemi şu an kullanılamaz bildiriyor" to DeckColors.coral
}

/** Visual chooser that mirrors the main deck's asymmetric layout; numbers match main-screen positions. */
internal fun showKeyChooser(host: KeyEditorHost) {
    val activity = host.activity
    val sheet = DeckSheet(activity, "Düzenlenecek tuşu seç", "${host.profileName()} · seçim komut göndermez")
    val style = sheet.style
    val slots = host.slots()
    fun tile(position: Int): View {
        val slot = slots[position]
        val name = host.title(slot)
        val frame = FrameLayout(activity)
        frame.addView(DeckTile(activity, slot, name, position == 4, position >= 5).apply {
            contentDescription = "Tuş ${position + 1}: $name. Düzenlemek için dokun"
            setOnClickListener { sheet.dismiss(); KeyEditor(host, position).open() }
        }, FrameLayout.LayoutParams(MATCH, MATCH))
        frame.addView(style.badge("${position + 1}", DeckColors.background).apply { importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO },
            FrameLayout.LayoutParams(WRAP, WRAP, Gravity.TOP or Gravity.START).apply { setMargins(style.dp(6), style.dp(6), 0, 0) })
        return frame
    }
    fun cellParams(weight: Float = 1f) = LinearLayout.LayoutParams(0, MATCH, weight).apply { setMargins(style.dp(4), style.dp(4), style.dp(4), style.dp(4)) }
    val deck = style.horizontal().apply { setPadding(style.dp(4), style.dp(4), style.dp(4), style.dp(4)) }
    val left = style.vertical()
    for (row in 0..1) {
        val line = style.horizontal()
        for (col in 0..1) line.addView(tile(row * 2 + col), cellParams())
        left.addView(line, LinearLayout.LayoutParams(MATCH, 0, 1f))
    }
    deck.addView(left, LinearLayout.LayoutParams(0, MATCH, 0.44f))
    val right = style.vertical()
    right.addView(tile(4), LinearLayout.LayoutParams(MATCH, 0, 2.1f).apply { setMargins(style.dp(4), style.dp(4), style.dp(4), style.dp(4)) })
    val audio = style.horizontal()
    for (position in 5..7) audio.addView(tile(position), cellParams())
    right.addView(audio, LinearLayout.LayoutParams(MATCH, 0, 1f))
    deck.addView(right, LinearLayout.LayoutParams(0, MATCH, 0.56f))
    sheet.setContent(deck)
    host.present(sheet, null)
}

/**
 * Tabbed key editor (Ad / Eylem / Simge / Renk). Every change edits a local draft only; the draft is
 * written solely by "Kaydet". Back, close and "Vazgeç" discard it.
 */
internal class KeyEditor(private val host: KeyEditorHost, private val position: Int) : LiveSheet {
    private val activity = host.activity
    private val profileId = host.profileId()
    private val original = host.slots()[position]
    private var draft = original
    private var choices = host.actionChoices()
    private var choiceSignature = signature(choices)
    private var tab = 0
    private val sheet = DeckSheet(activity, "", "", showClose = false)
    private val style = sheet.style
    private val page = style.vertical().apply { setPadding(style.dp(4), style.dp(8), style.dp(8), style.dp(12)) }
    private val pageScroll = ScrollView(activity)
    private val preview = style.vertical().apply { gravity = Gravity.CENTER_HORIZONTAL; setPadding(style.dp(10), style.dp(8), 0, 0) }
    private val previewScroll = ScrollView(activity).apply { addView(preview) }
    private val previewTile = FrameLayout(activity)
    private val previewAction = style.text("", 12f, Color.WHITE, bold = true, maxLines = 2, fixed = true).apply { gravity = Gravity.CENTER }
    private val previewState = style.text("", 11f, DeckColors.muted, maxLines = 3, fixed = true).apply { gravity = Gravity.CENTER }
    private val labelField = style.field("Özel ad · boşsa varsayılan ad", MAX_LABEL)
    private val counter = style.text("", 12f, DeckColors.muted, maxLines = 1, fixed = true)
    private val fallback = style.text("", 12f, DeckColors.muted, maxLines = 2)
    private val tabs = TabBar(activity, style, listOf("Ad", "Eylem", "Simge", "Renk")) { showTab(it) }

    init {
        val body = style.vertical().apply { setPadding(style.dp(8), style.dp(6), style.dp(8), 0) }
        body.addView(tabs, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        val split = style.horizontal().apply { gravity = Gravity.TOP }
        pageScroll.addView(page)
        split.addView(pageScroll, LinearLayout.LayoutParams(0, MATCH, 1f))
        preview.addView(style.text("Önizleme · taslak", 12f, DeckColors.muted, bold = true, maxLines = 1, fixed = true))
        preview.addView(previewTile, LinearLayout.LayoutParams(MATCH, style.dp(84)).apply { topMargin = style.dp(4) })
        preview.addView(previewAction, style.lp(MATCH, WRAP, top = 6))
        preview.addView(previewState, style.lp(MATCH, WRAP, top = 2))
        split.addView(previewScroll, LinearLayout.LayoutParams(style.dp(150), MATCH))
        body.addView(split, LinearLayout.LayoutParams(MATCH, 0, 1f))
        sheet.setContent(body)
        sheet.addAction(style.button("Vazgeç", Tone.DANGER, header = true) { sheet.hideKeyboard(); sheet.dismiss() })
        sheet.addAction(style.button("Kaydet", Tone.PRIMARY, header = true) { save() })
        // With the keyboard open the large preview goes first; on very short heights the tabs follow,
        // keeping the header (with Kaydet) and the focused field visible.
        sheet.onHeightChanged = { height ->
            // 320dp screen minus status bar (and a bottom navbar on some devices) stays above 230dp; the IME does not.
            previewScroll.visibility = if (height < style.dp(230)) View.GONE else View.VISIBLE
            tabs.visibility = if (height < style.dp(176)) View.GONE else View.VISIBLE
        }
        labelField.setText(original.label)
        labelField.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(text: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(text: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(text: Editable?) { draft = draft.copy(label = text?.toString().orEmpty()); updateDraft() }
        })
        labelField.setOnEditorActionListener { _, action, _ ->
            if (action == EditorInfo.IME_ACTION_DONE) { sheet.hideKeyboard(); labelField.clearFocus(); true } else false
        }
        tabs.select(0)
        updateDraft()
    }

    fun open() { host.present(sheet, this) }

    override fun refresh(state: TelemetryState) {
        val next = host.actionChoices()
        val nextSignature = signature(next)
        if (nextSignature == choiceSignature) return
        choices = next; choiceSignature = nextSignature
        updateDraft()
        if (tab == 1) rebuildPage()
    }

    private fun signature(values: List<ActionChoice>) = values.joinToString("|") { "${it.id}:${it.state}:${it.label}" }
    private fun choiceFor(id: String) = choices.firstOrNull { it.id == id }

    private fun save() {
        if (host.save(profileId, position, draft)) { sheet.hideKeyboard(); sheet.dismiss() }
        else sheet.setSubtitle("Kaydedilmedi: etkin profil değişti", DeckColors.coral)
    }

    private fun showTab(index: Int) {
        tab = index
        if (index != 0) { sheet.hideKeyboard(); labelField.clearFocus() }
        rebuildPage()
        pageScroll.scrollTo(0, 0)
    }

    private fun rebuildPage() {
        page.removeAllViews()
        page.addView(when (tab) { 0 -> namePage(); 1 -> actionPage(); 2 -> iconPage(); else -> colorPage() }, LinearLayout.LayoutParams(MATCH, WRAP))
    }

    private fun updateDraft() {
        val current = draft.normalized()
        val name = host.title(current)
        sheet.setTitle("Tuş ${position + 1} · $name")
        sheet.setSubtitle(if (current != original) "TASLAK · henüz kaydedilmedi" else "Kayıtlı hâliyle aynı", if (current != original) DeckColors.mint else DeckColors.muted)
        sheet.setLeading(miniTile(current))
        previewTile.removeAllViews()
        previewTile.addView(DeckTile(activity, current, name, false, position >= 5).apply {
            isClickable = false; isFocusable = false; importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
        }, FrameLayout.LayoutParams(MATCH, MATCH))
        val choice = choiceFor(current.action)
        val (status, color) = describe(current.action, choice)
        previewAction.text = if (current.action.isEmpty()) "Atanmadı" else choice?.label ?: current.action
        previewState.text = status; previewState.setTextColor(color)
        preview.contentDescription = "Önizleme: $name, ${previewAction.text}, $status"
        counter.text = "${labelField.text.length}/$MAX_LABEL"
        fallback.text = "Boşsa: ${host.title(current.copy(label = ""))}"
    }

    private fun miniTile(slot: DeckSlot): View = FrameLayout(activity).apply {
        background = style.surface(DeckColors.color(slot.palette), 10)
        importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
        addView(DeckIcon(activity, slot.icon, if (slot.palette == "mint") DeckColors.background else Color.WHITE),
            FrameLayout.LayoutParams(MATCH, MATCH).apply { setMargins(style.dp(7), style.dp(7), style.dp(7), style.dp(7)) })
    }

    private fun heading(title: String, hint: String): View = style.vertical().apply {
        addView(style.text(title, 18f, Color.WHITE, bold = true))
        addView(style.text(hint, 13f, DeckColors.muted))
    }

    /** The name widgets are created once so typed text survives tab switches; detach them from the previous page. */
    private fun detach(view: View) { (view.parent as? ViewGroup)?.removeView(view) }

    private fun namePage(): View = style.vertical().apply {
        detach(labelField); detach(fallback); detach(counter)
        addView(labelField, LinearLayout.LayoutParams(MATCH, WRAP))
        val meta = style.horizontal()
        meta.addView(fallback, LinearLayout.LayoutParams(0, WRAP, 1f))
        meta.addView(counter)
        addView(meta, style.lp(MATCH, WRAP, top = 4))
        addView(heading("Tuş adı", "En fazla $MAX_LABEL karakter. Boş bırakırsan Windows'taki veya varsayılan ad kullanılır."), style.lp(MATCH, WRAP, top = 8))
        addView(style.button("Adı temizle", Tone.QUIET) { labelField.setText("") }, style.lp(WRAP, style.dp(48), top = 6))
    }

    private fun actionPage(): View = style.vertical().apply {
        addView(heading("Windows eylemi", "Seçim yalnızca taslağı değiştirir; bilgisayara komut göndermez."))
        (listOf(ActionChoice("", "Atanmadı", ActionState.READY)) + choices).forEach { addView(actionRow(it), style.lp(MATCH, WRAP, top = 6)) }
        addView(style.note("Kısayol 1–4'ün açacağı EXE Windows'ta, Omnex › Telefon kısayolları bölümünde seçilir ve tüm profillerde ortaktır."), style.lp(MATCH, WRAP, top = 8))
    }

    private fun actionRow(choice: ActionChoice): View {
        val selected = draft.action == choice.id
        val (status, color) = describe(choice.id, if (choice.id.isEmpty()) null else choice)
        val row = style.horizontal().apply {
            minimumHeight = style.dp(56); setPadding(style.dp(10), style.dp(6), style.dp(10), style.dp(6))
            isClickable = true; isFocusable = true
            background = style.pressable(DeckColors.navy, if (selected) DeckColors.mint else null)
            contentDescription = "${choice.label}, $status" + if (selected) ", seçili" else ""
            setOnClickListener { draft = draft.copy(action = choice.id); updateDraft(); rebuildPage() }
        }
        row.addView(SheetGlyph(activity, if (selected) "radioOn" else "radio", if (selected) DeckColors.mint else DeckColors.muted), LinearLayout.LayoutParams(style.dp(22), style.dp(22)))
        val texts = style.vertical().apply { setPadding(style.dp(12), 0, 0, 0) }
        texts.addView(style.text(choice.label, 15f, Color.WHITE, bold = true, maxLines = 1))
        texts.addView(style.text(status, 12f, color, maxLines = 2))
        row.addView(texts, LinearLayout.LayoutParams(0, WRAP, 1f))
        return row
    }

    private fun iconPage(): View = style.vertical().apply {
        addView(style.text("Bir simge seç", 16f, Color.WHITE, bold = true, fixed = true))
        addView(style.text("10 simge · seçim taslağa uygulanır", 11f, DeckColors.muted, maxLines = 1, fixed = true))
        val cells = ICON_IDS.mapIndexed { index, id ->
            ChoiceCell(activity, style, DeckColors.navy).apply {
                addView(DeckIcon(activity, id), FrameLayout.LayoutParams(style.dp(32), style.dp(32), Gravity.CENTER))
                setChoice(ICON_NAMES.getOrElse(index) { id }, draft.icon == id)
                setOnClickListener { draft = draft.copy(icon = id); updateDraft(); rebuildPage() }
            }
        }
        addView(style.grid(cells, 5, style.dp(52)), style.lp(MATCH, WRAP, top = 6))
    }

    private fun colorPage(): View = style.vertical().apply {
        addView(heading("Bir renk seç", "Ana ekrandaki dört tuş rengi."))
        val cells = PALETTE_IDS.mapIndexed { index, id ->
            val selected = draft.palette == id
            val ink = if (id == "mint") DeckColors.background else Color.WHITE
            val name = PALETTE_NAMES.getOrElse(index) { id }
            ChoiceCell(activity, style, DeckColors.color(id), Color.WHITE).apply {
                addView(style.text(if (selected) "$name\n✓ Seçili" else name, 13f, ink, bold = true, fixed = true).apply { gravity = Gravity.CENTER },
                    FrameLayout.LayoutParams(WRAP, WRAP, Gravity.CENTER))
                setChoice(name, selected)
                setOnClickListener { draft = draft.copy(palette = id); updateDraft(); rebuildPage() }
            }
        }
        addView(style.grid(cells, 4, style.dp(84)), style.lp(MATCH, WRAP, top = 6))
    }
}

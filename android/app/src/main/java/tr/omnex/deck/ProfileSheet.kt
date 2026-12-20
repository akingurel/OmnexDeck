package tr.omnex.deck

import android.app.Activity
import android.graphics.Color
import android.text.Editable
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.inputmethod.EditorInfo
import android.widget.LinearLayout
import android.widget.ScrollView

private const val MAX_PROFILES = 20
private const val MAX_PROFILE_NAME = 24

/**
 * Profile list (selection only) with management actions in a separate column.
 * All limits mirror DeckPreferences: 20 profiles, 24-character names, last profile cannot be deleted.
 */
internal class ProfileSheet(
    private val activity: Activity,
    private val prefs: DeckPreferences,
    private val present: Presenter,
    private val changed: () -> Unit
) {
    val sheet = DeckSheet(activity, "Profiller")
    private val style = sheet.style
    private val list = style.vertical().apply { setPadding(0, style.dp(8), 0, style.dp(12)) }
    private val side = style.vertical().apply { setPadding(style.dp(12), style.dp(8), 0, style.dp(12)) }

    init {
        val body = style.horizontal().apply { gravity = Gravity.TOP; setPadding(style.dp(12), 0, style.dp(12), 0) }
        body.addView(ScrollView(activity).apply { addView(list) }, LinearLayout.LayoutParams(0, MATCH, 1f))
        body.addView(ScrollView(activity).apply { addView(side) }, LinearLayout.LayoutParams(style.dp(204), MATCH))
        sheet.setContent(body)
        render()
    }

    private fun render() {
        sheet.setSubtitle("${prefs.profiles.size}/$MAX_PROFILES profil · bu telefonda saklanır")
        list.removeAllViews()
        prefs.profiles.forEach { list.addView(row(it), style.lp(MATCH, WRAP, top = 6)) }
        side.removeAllViews()
        side.addView(style.text("Etkin profil", 12f, DeckColors.muted))
        side.addView(style.text(prefs.selected.name, 16f, Color.WHITE, bold = true, maxLines = 2))
        val full = prefs.profiles.size >= MAX_PROFILES
        side.addView(style.button("+ Yeni profil", Tone.PRIMARY) { nameSheet(rename = false) }.apply { isEnabled = !full }, style.lp(MATCH, style.dp(48), top = 8))
        if (full) side.addView(style.note("En fazla $MAX_PROFILES profil. Yeni eklemek için birini sil."))
        side.addView(style.button("Yeniden adlandır") { nameSheet(rename = true) }, style.lp(MATCH, style.dp(48), top = 8))
        val last = prefs.profiles.size <= 1
        side.addView(style.button("Profili sil", Tone.DANGER) { deleteSheet() }.apply { isEnabled = !last }, style.lp(MATCH, style.dp(48), top = 8))
        if (last) side.addView(style.note("Son profil silinemez."))
        val scope = style.card()
        scope.addView(style.text("Telefonda · profile özel", 12f, DeckColors.mint, bold = true))
        scope.addView(style.note("Tuş adı, simge, renk ve eylem seçimi."))
        scope.addView(style.text("Windows'ta · tüm profillerde ortak", 12f, DeckColors.mint, bold = true))
        scope.addView(style.note("Kısayol 1–4'ün açtığı EXE dosyaları."))
        side.addView(scope, style.lp(MATCH, WRAP, top = 10))
    }

    private fun row(profile: DeckProfile): View {
        val selected = profile.id == prefs.selectedId
        val row = style.horizontal().apply {
            minimumHeight = style.dp(56); setPadding(style.dp(10), style.dp(6), style.dp(10), style.dp(6))
            isClickable = true; isFocusable = true
            background = style.pressable(DeckColors.navy, if (selected) DeckColors.mint else null)
            contentDescription = if (selected) "${profile.name}, etkin profil" else "${profile.name}, seçmek için dokun"
            setOnClickListener {
                if (profile.id != prefs.selectedId) { prefs.select(profile.id); changed(); render() }
            }
        }
        row.addView(ProfileThumb(activity, profile.slots), LinearLayout.LayoutParams(style.dp(64), style.dp(36)))
        row.addView(style.text(profile.name, 16f, Color.WHITE, bold = true, maxLines = 1).apply { setPadding(style.dp(12), 0, style.dp(8), 0) }, LinearLayout.LayoutParams(0, WRAP, 1f))
        if (selected) {
            row.addView(SheetGlyph(activity, "check", DeckColors.mint), LinearLayout.LayoutParams(style.dp(18), style.dp(18)))
            row.addView(style.text("Etkin", 13f, DeckColors.mint, bold = true, maxLines = 1, fixed = true).apply { setPadding(style.dp(6), 0, 0, 0) })
        }
        return row
    }

    private fun nameSheet(rename: Boolean) {
        val target = prefs.selectedId
        val sheetTitle = if (rename) "Profili yeniden adlandır" else "Yeni profil"
        val name = DeckSheet(activity, sheetTitle, if (rename) prefs.selected.name else "Varsayılan 8 tuşla başlar", showClose = false)
        val s = name.style
        val field = s.field("Profil adı", MAX_PROFILE_NAME)
        if (rename) { field.setText(prefs.selected.name); field.setSelection(field.text.length) }
        val counter = s.text("", 12f, DeckColors.muted, maxLines = 1, fixed = true)
        val error = s.text("", 13f, DeckColors.coral, bold = true).apply { visibility = View.GONE }
        fun updateCounter() { counter.text = "${field.text.length}/$MAX_PROFILE_NAME" }
        fun showError(message: String) { error.text = message; error.visibility = View.VISIBLE; field.contentDescription = "Profil adı. Hata: $message" }
        fun save() {
            val value = field.text.toString()
            when {
                value.isBlank() -> showError("Profil adı girin.")
                !rename && prefs.profiles.size >= MAX_PROFILES -> showError("En fazla $MAX_PROFILES profil olabilir.")
                rename && prefs.selectedId != target -> showError("Etkin profil değişti; kaydedilmedi.")
                else -> {
                    if (rename) prefs.rename(value) else prefs.create(value)
                    changed(); name.hideKeyboard(); name.dismiss(); render()
                }
            }
        }
        field.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
            override fun afterTextChanged(s: Editable?) { updateCounter(); error.visibility = View.GONE; field.contentDescription = null }
        })
        field.setOnEditorActionListener { _, action, _ -> if (action == EditorInfo.IME_ACTION_DONE) { save(); true } else false }
        name.addAction(s.button("Vazgeç", header = true) { name.hideKeyboard(); name.dismiss() })
        name.addAction(s.button("Kaydet", Tone.PRIMARY, header = true) { save() })
        val box = s.vertical().apply { setPadding(s.dp(16), s.dp(10), s.dp(16), s.dp(12)) }
        box.addView(s.text("Profil adı", 14f, DeckColors.muted, bold = true))
        box.addView(field, s.lp(MATCH, WRAP, top = 6))
        val meta = s.horizontal()
        meta.addView(error, LinearLayout.LayoutParams(0, WRAP, 1f))
        meta.addView(counter)
        box.addView(meta, s.lp(MATCH, WRAP, top = 4))
        box.addView(s.note(if (rename) "Yalnızca ad değişir; tuş düzeni korunur." else "Yeni profil varsayılan sekiz tuşla oluşturulur ve etkin profil olur."), s.lp(MATCH, WRAP, top = 4))
        name.setContent(ScrollView(activity).apply { addView(box) })
        updateCounter()
        field.requestFocus()
        name.keyboardOnOpen = true
        present(name)
    }

    private fun deleteSheet() {
        if (prefs.profiles.size <= 1) return
        val target = prefs.selected
        val confirm = DeckSheet(activity, "Profil silinsin mi?", "Geri alınamaz")
        val s = confirm.style
        val box = s.vertical().apply { setPadding(s.dp(16), s.dp(10), s.dp(16), s.dp(12)) }
        val card = s.card().apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
        card.addView(ProfileThumb(activity, target.slots), LinearLayout.LayoutParams(s.dp(64), s.dp(36)))
        card.addView(s.text(target.name, 20f, Color.WHITE, bold = true, maxLines = 1).apply { setPadding(s.dp(12), 0, 0, 0) }, LinearLayout.LayoutParams(0, WRAP, 1f))
        box.addView(card, LinearLayout.LayoutParams(MATCH, WRAP))
        box.addView(s.para("Bu profilin sekiz tuşluk düzeni bu telefondan silinir. Windows'taki EXE atamaları değişmez.", 14f), s.lp(MATCH, WRAP, top = 8))
        val buttons = s.horizontal()
        buttons.addView(s.button("Vazgeç") { confirm.dismiss() }, LinearLayout.LayoutParams(0, s.dp(48), 1f).apply { rightMargin = s.dp(8) })
        buttons.addView(s.button("Profili sil", Tone.DANGER) {
            // Delete only the profile the user saw; DeckPreferences deletes the selected one.
            if (prefs.selectedId == target.id && prefs.profiles.size > 1) { prefs.deleteSelected(); changed() }
            confirm.dismiss(); render()
        }, LinearLayout.LayoutParams(0, s.dp(48), 1f))
        box.addView(buttons, s.lp(MATCH, WRAP, top = 10))
        confirm.setContent(ScrollView(activity).apply { addView(box) })
        present(confirm)
    }
}

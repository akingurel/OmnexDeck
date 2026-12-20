package tr.omnex.deck

import android.app.Activity
import android.graphics.Color
import android.graphics.Typeface
import android.view.Gravity
import android.widget.LinearLayout
import android.widget.ScrollView
import java.text.DateFormat
import java.util.Date

/** Connection condition with a short label for the main screen and a concrete next step for the connection sheet. */
internal enum class LinkIssue(val brief: String, val nextStep: String) {
    NONE("USB bağlı", "Hazır. Bağlantı koparsa Windows'ta USB bağla düğmesine yeniden bas."),
    WAITING("USB bekleniyor", "Telefonu USB kablosuyla bağla, Windows'ta Omnex Deck'i aç ve USB bağla düğmesine bas."),
    NO_USB("USB bağlı değil", "Windows'ta USB bağla düğmesine bas. Kablo takılıysa telefonda USB hata ayıklama iznini kontrol et."),
    TIMEOUT("Yanıt yok", "Windows'ta Omnex Deck'in açık olduğunu kontrol et. Telefon her 2 saniyede yeniden dener."),
    STALE("Veri eski", "Bağlantı var ama sensör verisi yenilenmiyor. Windows'ta Omnex Deck'i kapatıp yeniden aç."),
    AUTH("Eşleştirme geçersiz", "Yeniden eşleştir'e bas ve Windows'ta yeni bir eşleştirme kodu aç."),
    CERT("Kimlik doğrulanamadı", "Telefonun tarih ve saatini kontrol et. Windows'taki sertifika değiştiyse yeniden eşleştir ve kimliği karşılaştır."),
    OTHER("Bağlantı hatası", "USB kablosunu ve Windows uygulamasını kontrol et; telefon otomatik olarak yeniden dener.")
}

/** Last failed command, kept so a compact footer message never hides the full reason. */
internal class CommandFailure(val command: String, val reason: String, val at: Long)

internal class ConnectionSheet(
    private val activity: Activity,
    private val present: Presenter,
    private val lastFailure: () -> CommandFailure?,
    private val repair: () -> Unit
) : LiveSheet {
    val sheet = DeckSheet(activity, "USB bağlantısı", "Yalnız USB · şifreli · sertifika sabitlenmiş")
    private val style = sheet.style
    private val content = style.vertical().apply { setPadding(0, style.dp(8), 0, style.dp(12)) }

    init {
        val body = style.horizontal().apply { gravity = Gravity.TOP; setPadding(style.dp(12), 0, style.dp(12), 0) }
        body.addView(ScrollView(activity).apply { addView(content) }, LinearLayout.LayoutParams(0, MATCH, 1f))
        val side = style.vertical().apply { setPadding(style.dp(12), style.dp(8), 0, 0) }
        side.addView(style.text("Eşleştirme", 13f, DeckColors.muted, bold = true))
        side.addView(style.note("Eşleştirme geçersizse veya bilgisayar kimliği değiştiyse kullan. Onay vermeden hiçbir şey değişmez."))
        side.addView(style.button("Yeniden eşleştir", Tone.DANGER) { confirmRepair() }, style.lp(MATCH, style.dp(48), top = 8))
        side.addView(style.button("Kapat") { sheet.dismiss() }, style.lp(MATCH, style.dp(48), top = 8))
        body.addView(ScrollView(activity).apply { addView(side) }, LinearLayout.LayoutParams(style.dp(190), MATCH))
        sheet.setContent(body)
    }

    override fun refresh(state: TelemetryState) {
        content.removeAllViews()
        val ok = state.fresh
        val head = style.card()
        head.addView(style.text(if (ok) "● Bağlı" else "● ${state.issue.brief}", 20f, if (ok) DeckColors.mint else DeckColors.coral, bold = true, maxLines = 1))
        if (ok) {
            head.addView(style.valueRow("Bilgisayar", state.data?.optString("computer").orEmpty().ifBlank { "—" }))
            head.addView(style.valueRow("Son veri", "${state.ageSeconds()} sn önce"))
        } else {
            // Full reason: the footer only shows the short label.
            head.addView(style.para(state.reason, 14f))
        }
        content.addView(head, LinearLayout.LayoutParams(MATCH, WRAP))
        val next = style.card()
        next.addView(style.text("Sonraki adım", 13f, DeckColors.mint, bold = true))
        next.addView(style.para(if (ok) LinkIssue.NONE.nextStep else state.issue.nextStep, 14f))
        content.addView(next, style.lp(MATCH, WRAP, top = 8))
        lastFailure()?.let { failure ->
            val card = style.card().apply { background = style.surface(DeckColors.navy, 14, DeckColors.coral, 1) }
            card.addView(style.text("Son komut hatası · ${DateFormat.getTimeInstance(DateFormat.MEDIUM).format(Date(failure.at))}", 13f, DeckColors.coral, bold = true))
            card.addView(style.para("${failure.command}: ${failure.reason}", 14f))
            content.addView(card, style.lp(MATCH, WRAP, top = 8))
        }
    }

    private fun confirmRepair() {
        val confirm = DeckSheet(activity, "Yeniden eşleştirilsin mi?", "Onay vermeden hiçbir şey değişmez")
        val s = confirm.style
        val box = s.vertical().apply { setPadding(s.dp(16), s.dp(8), s.dp(16), s.dp(12)) }
        box.addView(s.para("Eşleştirme ekranına geçilir. Devam etmek için:", 15f, Color.WHITE, bold = true))
        listOf(
            "Windows'ta Bağlantı › Kodu aç ile yeni 6 haneli kod oluştur.",
            "Kodu telefona gir.",
            "Sertifika kimliğini Windows'takiyle karakter karakter karşılaştır."
        ).forEachIndexed { index, step -> box.addView(s.para("${index + 1}  $step", 14f)) }
        box.addView(s.note("Yeni eşleştirme tamamlanana kadar tuşlar çalışmaz. Kayıtlı eşleştirme silinmez; uygulamayı yeniden açarsan önceki eşleştirme kullanılır."))
        val buttons = s.horizontal()
        buttons.addView(s.button("Vazgeç") { confirm.dismiss() }, LinearLayout.LayoutParams(0, s.dp(48), 1f).apply { rightMargin = s.dp(8) })
        buttons.addView(s.button("Evet, yeniden eşleştir", Tone.DANGER) { confirm.dismiss(); sheet.dismiss(); repair() }, LinearLayout.LayoutParams(0, s.dp(48), 1f))
        box.addView(buttons, s.lp(MATCH, WRAP, top = 10))
        confirm.setContent(ScrollView(activity).apply { addView(box) })
        present(confirm)
    }
}

/**
 * Manual certificate comparison before pairing. Trust is only granted by the explicit "Aynı" action;
 * back, close and "Farklı" all cancel without storing anything.
 */
internal fun fingerprintSheet(activity: Activity, fingerprint: String, onSame: () -> Unit): DeckSheet {
    val sheet = DeckSheet(activity, "Bilgisayar kimliğini karşılaştır", "Yalnızca birebir aynıysa eşleştir")
    val s = sheet.style
    val body = s.vertical().apply { setPadding(s.dp(16), s.dp(8), s.dp(16), s.dp(12)) }
    body.addView(s.para("Windows uygulamasında gösterilen sertifika kimliğini aşağıdakiyle grup grup karşılaştır. Tek karakter bile farklıysa eşleştirme.", 14f))
    val groups = fingerprint.chunked(8)
    val code = s.text(groups.chunked(4).joinToString("\n") { it.joinToString("  ") }, 18f, Color.WHITE).apply {
        typeface = Typeface.create(Typeface.MONOSPACE, Typeface.BOLD); gravity = Gravity.CENTER
        setLineSpacing(s.dp(6).toFloat(), 1f)
        contentDescription = groups.mapIndexed { index, group -> "Grup ${index + 1}: ${group.toCharArray().joinToString(" ")}" }.joinToString(". ")
    }
    body.addView(s.card().apply { addView(code, LinearLayout.LayoutParams(MATCH, WRAP)) }, s.lp(MATCH, WRAP, top = 8))
    var decided = false
    val buttons = s.horizontal()
    buttons.addView(s.button("Farklı · Vazgeç") { sheet.dismiss() }, LinearLayout.LayoutParams(0, s.dp(48), 1f).apply { rightMargin = s.dp(8) })
    buttons.addView(s.button("Aynı · Eşleştir", Tone.PRIMARY) {
        if (!decided) { decided = true; sheet.dismiss(); onSame() }
    }, LinearLayout.LayoutParams(0, s.dp(48), 1f))
    body.addView(buttons, s.lp(MATCH, WRAP, top = 10))
    sheet.setContent(ScrollView(activity).apply { addView(body) })
    return sheet
}

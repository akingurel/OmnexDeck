package tr.omnex.deck

import android.app.Activity
import android.graphics.Color
import android.os.SystemClock
import android.view.Gravity
import android.view.View
import android.widget.LinearLayout
import android.widget.ScrollView
import org.json.JSONObject
import java.util.Locale

/** Immutable view of the activity's connection/telemetry state, handed to every open live sheet. */
internal class TelemetryState(
    val connected: Boolean,
    val data: JSONObject?,
    val sampledAtElapsed: Long,
    val issue: LinkIssue,
    val reason: String,
    val busy: Boolean,
    val cleanAllowed: Boolean,
    val active: Boolean,
    val cleanWaitSeconds: Int = 0
) {
    val canClean: Boolean get() = active && connected && !busy && cleanAllowed && cleanWaitSeconds == 0
    val fresh: Boolean get() = connected && data != null
    fun ageSeconds(): Long = ((SystemClock.elapsedRealtime() - sampledAtElapsed) / 1000).coerceAtLeast(0)
}

/** A sheet that re-renders on every poll, stale transition, pause and busy change. */
internal interface LiveSheet { fun refresh(state: TelemetryState) }

/** Interpretation of the host's existing /v1/status JSON. Missing or non-positive temperatures are never shown as 0. */
internal object SensorMath {
    private val ignoredNames = listOf("resolution", "limit", "threshold")
    private val gpuLoadNames = listOf("GPU Core", "GPU Total", "D3D 3D")

    fun number(json: JSONObject, key: String): Double? = if (json.isNull(key)) null else json.optDouble(key, Double.NaN).takeIf { it.isFinite() }
    fun format(value: Double?): String = value?.let { String.format(Locale.getDefault(), "%.0f", it) } ?: "—"
    fun sensors(data: JSONObject?): List<JSONObject> {
        val values = data?.optJSONArray("sensors") ?: return emptyList()
        return (0 until values.length()).mapNotNull { values.optJSONObject(it) }
    }
    fun isMeasurement(sensor: JSONObject): Boolean = ignoredNames.none { sensor.optString("name").contains(it, true) }
    private fun validTemperature(sensor: JSONObject): Boolean =
        sensor.optString("unit") == "°C" && number(sensor, "value")?.let { it > 0 } == true && isMeasurement(sensor)
    private val gpuCoreNames = listOf("GPU Core", "GPU Package")
    private val cpuCoreNames = listOf("CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)")
    private val notCore = listOf("hot spot", "hotspot", "junction", "memory")
    private fun temperatures(all: List<JSONObject>, kind: String): List<Pair<String, Double>> =
        all.filter { validTemperature(it) && it.optString("kind").startsWith(kind) }.mapNotNull { s -> number(s, "value")?.let { s.optString("name") to it } }

    /**
     * The one "CPU"/"GPU" temperature. GPU means the core, as in the NVIDIA driver and MSI Center, never the hot spot
     * or memory junction. Same rule as Omnex.Core.PrimaryTemperature on the PC.
     */
    fun primaryTemperature(all: List<JSONObject>, kind: String): Double? = selectPrimary(kind, temperatures(all, kind))
    fun selectPrimary(kind: String, values: List<Pair<String, Double>>): Double? {
        val gpu = kind.startsWith("Gpu")
        for (name in if (gpu) gpuCoreNames else cpuCoreNames)
            values.filter { it.first.equals(name, true) }.maxOfOrNull { it.second }?.let { return it }
        return values.filter { v -> !gpu || notCore.none { v.first.contains(it, true) } }.maxOfOrNull { it.second }
    }
    /** Caption under the main temperature; names the GPU hot spot instead of passing it off as the GPU temperature. */
    fun temperatureCaption(all: List<JSONObject>, kind: String): String {
        if (primaryTemperature(all, kind) == null) return "Sıcaklık okunamıyor"
        if (!kind.startsWith("Gpu")) return "İşlemci çekirdeği"
        val hot = temperatures(all, kind).filter { it.first.contains("hot spot", true) || it.first.contains("hotspot", true) }.maxOfOrNull { it.second }
        return if (hot == null) "Çekirdek" else "Çekirdek · en sıcak nokta ${format(hot)} °C"
    }
    fun cpuLoad(data: JSONObject): Double? = number(data, "cpuLoad")
    fun memoryLoad(data: JSONObject): Double? = number(data, "memoryLoad")
    fun gpuLoad(all: List<JSONObject>): Double? =
        all.filter { it.optString("kind").startsWith("Gpu") && it.optString("unit") == "%" && it.optString("name") in gpuLoadNames }
            .mapNotNull { number(it, "value") }.maxOrNull()
    fun memoryRows(data: JSONObject): List<JSONObject> = sensors(data).filter { sensor ->
        sensor.optString("kind").contains("Memory", true) && isMeasurement(sensor) &&
            (sensor.optString("unit") != "°C" || number(sensor, "value")?.let { it > 0 } == true)
    }
    /** Human reading of one row; unreadable temperatures say so instead of showing 0 °C. */
    fun reading(sensor: JSONObject): String {
        val unit = sensor.optString("unit"); val value = number(sensor, "value")
        return when {
            unit == "°C" && (value == null || value <= 0) -> "okunamıyor"
            value == null -> "—"
            unit == "%" -> "${format(value)}%"
            else -> "${format(value)} $unit"
        }
    }
    fun unitOrder(unit: String): Int = when (unit) { "%" -> 0; "°C" -> 1; else -> 2 }
}

internal object TelemetryViews {
    fun offline(style: DeckStyle, state: TelemetryState): View = style.card().apply {
        addView(style.text("Güncel veri yok", 18f, DeckColors.coral, bold = true))
        addView(style.para(state.reason))
        addView(style.para("Sonraki adım: ${state.issue.nextStep}", 13f, DeckColors.muted))
    }

    fun metric(style: DeckStyle, title: String, value: String, caption: String, valueColor: Int = Color.WHITE): View = style.card().apply {
        addView(style.text(title, 12f, DeckColors.muted, maxLines = 1))
        addView(style.text(value, 30f, valueColor, bold = true, maxLines = 1, fixed = true))
        addView(style.text(caption, 12f, DeckColors.muted, maxLines = 2))
        contentDescription = "$title: $value. $caption"
    }

    fun freshness(style: DeckStyle, state: TelemetryState): View {
        val computer = state.data?.optString("computer").orEmpty().ifBlank { "bilgisayar" }
        return style.text("Son ölçüm ${state.ageSeconds()} sn önce · $computer · her 2 sn yenilenir", 12f, DeckColors.muted, maxLines = 2)
    }

    fun warning(style: DeckStyle, data: JSONObject): View? {
        if (data.isNull("warning")) return null
        val text = data.optString("warning").ifBlank { return null }
        return style.card().apply { background = style.surface(DeckColors.navy, 14, DeckColors.coral, 1); addView(style.para(text, 13f)) }
    }
}

/** CPU and GPU readings with a separate filter for each; only values present in the current sample are drawn. */
internal class SensorSheet(activity: Activity, initialTab: Int) : LiveSheet {
    val sheet = DeckSheet(activity, "Sensörler", "Anlık değerler · geçmiş kaydı tutulmaz")
    private val style = sheet.style
    private val content = style.vertical().apply { setPadding(style.dp(4), style.dp(8), style.dp(4), style.dp(12)) }
    private var tab = initialTab.coerceIn(0, 1)
    private var last: TelemetryState? = null
    private val tabs = TabBar(activity, style, listOf("CPU", "GPU")) { index -> tab = index; last?.let { refresh(it) } }

    init {
        val page = style.vertical().apply { setPadding(style.dp(8), style.dp(6), style.dp(8), 0) }
        page.addView(tabs, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        page.addView(ScrollView(activity).apply { addView(content) }, LinearLayout.LayoutParams(MATCH, 0, 1f))
        sheet.setContent(page)
        tabs.select(tab, notify = false)
    }

    override fun refresh(state: TelemetryState) {
        last = state
        content.removeAllViews()
        val data = state.data
        if (!state.fresh || data == null) { content.addView(TelemetryViews.offline(style, state)); return }
        val kind = if (tab == 0) "Cpu" else "Gpu"
        val name = if (tab == 0) "CPU" else "GPU"
        val all = SensorMath.sensors(data)
        val load = if (tab == 0) SensorMath.cpuLoad(data) else SensorMath.gpuLoad(all)
        val temperature = SensorMath.primaryTemperature(all, kind)
        val summary = style.horizontal().apply { gravity = Gravity.TOP }
        summary.addView(TelemetryViews.metric(style, "$name yükü", load?.let { "${SensorMath.format(it)}%" } ?: "—",
            if (load == null) "Bu bağlantıdan bildirilmiyor" else "Anlık ölçüm"), LinearLayout.LayoutParams(0, WRAP, 1f).apply { rightMargin = style.dp(8) })
        summary.addView(TelemetryViews.metric(style, "$name sıcaklığı", temperature?.let { "${SensorMath.format(it)} °C" } ?: "—",
            SensorMath.temperatureCaption(all, kind)), LinearLayout.LayoutParams(0, WRAP, 1f))
        content.addView(summary, LinearLayout.LayoutParams(MATCH, WRAP))
        content.addView(TelemetryViews.freshness(style, state), style.lp(MATCH, WRAP, top = 6))
        TelemetryViews.warning(style, data)?.let { content.addView(it, style.lp(MATCH, WRAP, top = 8)) }
        val rows = all.filter { it.optString("kind").startsWith(kind) && SensorMath.isMeasurement(it) }
        if (rows.isEmpty()) {
            content.addView(style.para("Bu bilgisayar $name için ayrıntılı sensör bildirmiyor.", 14f, DeckColors.muted), style.lp(MATCH, WRAP, top = 8))
            return
        }
        rows.groupBy { it.optString("hardware").ifBlank { name } }.forEach { (hardware, group) ->
            val card = style.card()
            card.addView(style.text(hardware, 13f, DeckColors.mint, bold = true, maxLines = 2))
            group.sortedWith(compareBy<JSONObject>({ SensorMath.unitOrder(it.optString("unit")) }, { it.optString("name") })).forEach { sensor ->
                card.addView(style.valueRow(sensor.optString("name").ifBlank { "Sensör" }, SensorMath.reading(sensor)))
            }
            content.addView(card, style.lp(MATCH, WRAP, top = 8))
        }
    }
}

/** Current RAM usage, existing memory sensors, and the cleanup action with an explicit reason when unavailable. */
internal class MemorySheet(activity: Activity, private val clean: () -> Unit) : LiveSheet {
    val sheet = DeckSheet(activity, "Bellek", "Anlık RAM kullanımı")
    private val style = sheet.style
    private val content = style.vertical().apply { setPadding(0, style.dp(8), 0, style.dp(12)) }
    private val cleanButton = style.button("RAM'i temizle", Tone.PRIMARY) { clean() }
    private val cleanNote = style.note("")

    init {
        val body = style.horizontal().apply { gravity = Gravity.TOP; setPadding(style.dp(12), 0, style.dp(12), 0) }
        body.addView(ScrollView(activity).apply { addView(content) }, LinearLayout.LayoutParams(0, MATCH, 1f))
        val side = style.vertical().apply { setPadding(style.dp(12), style.dp(8), 0, 0) }
        side.addView(cleanButton, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        side.addView(cleanNote, style.lp(MATCH, WRAP, top = 4))
        side.addView(style.note("Temizleme uygulamaları kapatmaz; RAM'deki çalışma kümelerini küçültür. Uygulamalar belleği yeniden kullandıkça kullanım artabilir. Kalıcı hızlanma garantisi yoktur."), style.lp(MATCH, WRAP, top = 8))
        body.addView(ScrollView(activity).apply { addView(side) }, LinearLayout.LayoutParams(style.dp(200), MATCH))
        sheet.setContent(body)
    }

    override fun refresh(state: TelemetryState) {
        content.removeAllViews()
        val data = state.data
        if (!state.fresh || data == null) content.addView(TelemetryViews.offline(style, state))
        else {
            val load = SensorMath.memoryLoad(data)
            content.addView(TelemetryViews.metric(style, "RAM kullanımı", load?.let { "${SensorMath.format(it)}%" } ?: "—",
                if (load == null) "Bu bağlantıdan bildirilmiyor" else "Windows'un bildirdiği anlık doluluk"))
            if (load != null) content.addView(usageBar(load), style.lp(MATCH, style.dp(8), top = 8))
            content.addView(TelemetryViews.freshness(style, state), style.lp(MATCH, WRAP, top = 6))
            val rows = SensorMath.memoryRows(data)
            val card = style.card()
            if (rows.isEmpty()) card.addView(style.para("Kapasite ve boş bellek bu bağlantıdan bildirilmiyor.", 13f, DeckColors.muted))
            else rows.forEach { card.addView(style.valueRow(it.optString("name").ifBlank { "Bellek" }, SensorMath.reading(it))) }
            content.addView(card, style.lp(MATCH, WRAP, top = 8))
        }
        cleanButton.isEnabled = state.canClean
        cleanButton.text = if (state.cleanWaitSeconds > 0) "${state.cleanWaitSeconds} sn bekle" else "RAM'i temizle"
        cleanNote.text = when {
            state.canClean -> "Komut bilgisayara gönderilir; ardından ölçülen sonuç gösterilir."
            !state.active -> "Uygulama ön plana gelince yenilenir."
            !state.connected -> "Kullanılamaz: ${state.issue.brief}."
            state.busy -> "Bir komut sürüyor; bitince tekrar deneyebilirsin."
            state.cleanWaitSeconds > 0 -> "Tekrar denemeden önce bekleyin. Bilgisayarın süre sınırı ayrıca uygulanır."
            else -> "Bilgisayar temizlemeyi şu an kullanılamaz bildiriyor."
        }
    }

    private fun usageBar(percent: Double): View {
        val filled = percent.coerceIn(0.0, 100.0).toFloat()
        return LinearLayout(style.context).apply {
            background = style.surface(DeckColors.navy, 4)
            importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
            addView(View(context).apply { background = style.surface(if (filled >= 85f) DeckColors.coral else DeckColors.mint, 4) }, LinearLayout.LayoutParams(0, MATCH, filled))
            addView(View(context), LinearLayout.LayoutParams(0, MATCH, 100f - filled))
        }
    }
}

/** Parsed host answer for memoryClean. Missing measurements are kept as null and never reported as success. */
internal class MemoryOutcome(
    val before: Double?, val after: Double?, val trimmed: Int?, val skipped: Int?,
    val error: String? = null, val retryLater: Boolean = false, val uncertain: Boolean = false
) {
    val complete: Boolean get() = error == null && before != null && after != null

    companion object {
        fun failed(reason: String, retryLater: Boolean, uncertain: Boolean = false) = MemoryOutcome(null, null, null, null, reason, retryLater, uncertain)
        fun parse(response: String?): MemoryOutcome {
            val result = try { response?.let { JSONObject(it).optJSONObject("result") } } catch (_: Exception) { null }
            fun bytes(key: String): Double? = result?.let { SensorMath.number(it, key) }?.takeIf { it >= 0 }
            fun count(key: String): Int? = result?.takeIf { it.has(key) && !it.isNull(key) }?.optInt(key, -1)?.takeIf { it >= 0 }
            return MemoryOutcome(bytes("beforeUsedBytes"), bytes("afterUsedBytes"), count("trimmedProcesses"), count("skippedProcesses"))
        }
    }
}

internal fun memoryResultSheet(activity: Activity, outcome: MemoryOutcome): DeckSheet {
    val failed = outcome.error != null
    val sheet = DeckSheet(activity, if (outcome.uncertain) "Sonuç alınamadı" else if (failed) "RAM temizlenemedi" else "RAM temizleme sonucu",
        if (outcome.uncertain) "Temizlemenin sonucu bilinmiyor" else if (failed) "Komut tamamlanmadı" else "Bilgisayarın ölçtüğü toplam kullanım")
    val style = sheet.style
    fun gb(bytes: Double) = String.format(Locale.getDefault(), "%.2f GB", bytes / 1073741824.0)
    val body = style.vertical().apply { setPadding(style.dp(12), style.dp(8), style.dp(12), style.dp(12)) }
    when {
        failed -> body.addView(style.card().apply {
            background = style.surface(DeckColors.navy, 14, DeckColors.coral, 1)
            addView(style.para(outcome.error.orEmpty(), 15f, Color.WHITE, bold = true))
            addView(style.para(if (outcome.uncertain) "Komut bilgisayara ulaşmış olabilir; bağlantı kesildiği için sonuç bilinmiyor. Otomatik tekrar gönderilmedi."
                else if (outcome.retryLater) "Bilgisayar iki temizleme arasında 30 saniye bekletir. Süre dolunca tekrar dene."
                else "Komut otomatik olarak tekrar gönderilmedi. Bağlantı ayrıntısı için alt durum yazısına dokun.", 13f, DeckColors.muted))
        })
        else -> {
            val before = outcome.before; val after = outcome.after
            val row = style.horizontal().apply { gravity = Gravity.TOP }
            fun add(view: View, last: Boolean = false) = row.addView(view, LinearLayout.LayoutParams(0, WRAP, 1f).apply { if (!last) rightMargin = style.dp(8) })
            add(TelemetryViews.metric(style, "Önce", before?.let(::gb) ?: "—", if (before == null) "Bildirilmedi" else "Temizlemeden hemen önce"))
            add(TelemetryViews.metric(style, "Sonra", after?.let(::gb) ?: "—", if (after == null) "Bildirilmedi" else "Temizlemeden hemen sonra"))
            if (before != null && after != null) {
                val difference = before - after
                val (value, caption, color) = when {
                    difference > 0 -> Triple(gb(difference), "daha az kullanım", DeckColors.mint)
                    difference < 0 -> Triple(gb(-difference), "daha fazla kullanım", DeckColors.coral)
                    else -> Triple(gb(0.0), "değişmedi", Color.WHITE)
                }
                add(TelemetryViews.metric(style, "Anlık fark", value, caption, color), last = true)
            } else add(TelemetryViews.metric(style, "Anlık fark", "—", "Hesaplanamadı"), last = true)
            body.addView(row, LinearLayout.LayoutParams(MATCH, WRAP))
            val counts = style.card()
            counts.addView(style.valueRow("İşlenen uygulama", outcome.trimmed?.toString() ?: "bildirilmedi"))
            counts.addView(style.valueRow("Atlanan işlem", outcome.skipped?.toString() ?: "bildirilmedi"))
            body.addView(counts, style.lp(MATCH, WRAP, top = 8))
            if (!outcome.complete) body.addView(style.para("Komut bilgisayara ulaştı ama ölçüm sonucu eksik geldi. Temizlemenin etkisi bilinmiyor; başarılı sayılmadı.", 14f, DeckColors.coral), style.lp(MATCH, WRAP, top = 8))
        }
    }
    body.addView(style.note("Bu ölçüm sistemdeki diğer bellek hareketlerini de içerir. Temizleme kalıcı hızlanma garantisi vermez; uygulamalar belleği yeniden kullandıkça kullanım artabilir."), style.lp(MATCH, WRAP, top = 8))
    body.addView(style.button("Tamam", Tone.PRIMARY) { sheet.dismiss() }, LinearLayout.LayoutParams(style.dp(160), style.dp(48)).apply { topMargin = style.dp(8); gravity = Gravity.END })
    sheet.setContent(ScrollView(activity).apply { addView(body) })
    return sheet
}

package tr.omnex.deck

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.DashPathEffect
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.graphics.Typeface
import android.os.Handler
import android.os.SystemClock
import android.util.Base64
import android.util.LruCache
import android.view.MotionEvent
import android.view.View
import android.view.ViewConfiguration
import android.view.ViewGroup
import org.json.JSONObject
import java.util.Locale
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors
import kotlin.math.abs
import kotlin.math.roundToInt
import kotlin.properties.Delegates

internal object StudioPalette {
    val background = DeckColors.background
    val panel = Color.rgb(13, 27, 64)
    val panelHigh = Color.rgb(22, 41, 90)
    val line = Color.rgb(38, 58, 108)
    val muted = DeckColors.muted
    val purple = Color.rgb(132, 96, 255)
    val amber = Color.rgb(255, 190, 80)

    fun fill(name: String): Int = when (name) {
        "blue" -> DeckColors.blue; "coral" -> DeckColors.coral; "mint" -> DeckColors.mint
        "purple" -> purple; "amber" -> amber; else -> DeckColors.navy
    }
    fun ink(name: String): Int = if (name == "mint" || name == "amber") DeckColors.background else Color.WHITE
    fun title(name: String): String = when (name) {
        "navy" -> "Lacivert"; "blue" -> "Mavi"; "coral" -> "Mercan"; "mint" -> "Nane"; "purple" -> "Mor"; "amber" -> "Kehribar"; else -> name
    }
}

/** Crisp stroke icons drawn in a 64-unit box. All drawing happens on the main thread, so shared scratch objects are safe. */
internal object StudioIcons {
    private val scratch = RectF()
    private val path = Path()

    fun title(icon: String): String = when (icon) {
        "auto" -> "Otomatik"; "app" -> "Uygulama"; "globe" -> "Web"; "code" -> "Kod"; "music" -> "Müzik"; "capture" -> "Ekran"
        "play" -> "Oynat"; "mute" -> "Sessiz"; "minus" -> "Ses −"; "plus" -> "Ses +"; "ram" -> "Bellek"; "folder" -> "Klasör"
        "keyboard" -> "Klavye"; "sequence" -> "Çoklu"; "mic" -> "Mikrofon"; "next" -> "Sonraki"; "previous" -> "Önceki"
        else -> if (icon.startsWith("asset:")) "Windows simgesi" else icon
    }

    fun forAction(action: StudioAction): String = when (action.kind) {
        "app", "legacyApp" -> "app"; "url" -> "globe"; "folder" -> "folder"; "hotkey" -> "keyboard"; "screenshot" -> "capture"
        "memoryClean" -> "broom"; "sequence" -> "sequence"
        "media" -> when (action.target) {
            "next" -> "next"; "previous" -> "previous"; "mute" -> "mute"; "volumeDown" -> "minus"; "volumeUp" -> "plus"; "microphone" -> "mic"; else -> "play"
        }
        else -> "add"
    }

    fun vectorFor(tile: StudioTile): String =
        if (tile.icon == "auto" || tile.icon.startsWith("asset:")) forAction(tile.action) else tile.icon

    /** Remote bitmap id: an explicit asset, or the catalog icon of an application tile using the automatic/app icon. */
    fun remoteId(tile: StudioTile): String? = when {
        tile.icon.startsWith("asset:") -> tile.icon.substring(6).takeIf { StudioRules.isId(it) }
        tile.action.kind == "app" && (tile.icon == "auto" || tile.icon == "app") -> tile.action.target.takeIf { StudioRules.isId(it) }
        else -> null
    }

    fun draw(canvas: Canvas, kind: String, x: Float, y: Float, size: Float, ink: Int, paint: Paint, cut: Int = DeckColors.background) {
        if (size <= 0f) return
        canvas.save(); canvas.translate(x, y); canvas.scale(size / 64f, size / 64f)
        paint.shader = null; paint.pathEffect = null; paint.alpha = 255
        paint.color = ink; paint.strokeWidth = 5f; paint.style = Paint.Style.STROKE
        paint.strokeCap = Paint.Cap.ROUND; paint.strokeJoin = Paint.Join.ROUND
        fun line(a: Float, b: Float, c: Float, d: Float) = canvas.drawLine(a, b, c, d, paint)
        fun poly(close: Boolean, fill: Boolean, vararg v: Float) {
            path.reset(); path.moveTo(v[0], v[1]); var i = 2
            while (i < v.size) { path.lineTo(v[i], v[i + 1]); i += 2 }
            if (close) path.close()
            paint.style = if (fill) Paint.Style.FILL else Paint.Style.STROKE
            canvas.drawPath(path, paint); paint.style = Paint.Style.STROKE
        }
        fun fillRound(l: Float, t: Float, r: Float, b: Float, rad: Float) { paint.style = Paint.Style.FILL; canvas.drawRoundRect(l, t, r, b, rad, rad, paint); paint.style = Paint.Style.STROKE }
        fun speaker() { poly(true, true, 6f, 24f, 18f, 24f, 33f, 12f, 33f, 52f, 18f, 40f, 6f, 40f) }
        when (kind) {
            "globe" -> { canvas.drawCircle(32f, 32f, 24f, paint); canvas.drawOval(21f, 8f, 43f, 56f, paint); line(9f, 24f, 55f, 24f); line(9f, 40f, 55f, 40f) }
            "code" -> { poly(false, false, 20f, 17f, 6f, 32f, 20f, 47f); poly(false, false, 44f, 17f, 58f, 32f, 44f, 47f); line(38f, 10f, 26f, 54f) }
            "music" -> {
                poly(false, false, 24f, 45f, 24f, 17f, 49f, 10f, 49f, 39f); line(24f, 24f, 49f, 17f)
                paint.style = Paint.Style.FILL; canvas.drawOval(10f, 41f, 24f, 53f, paint); canvas.drawOval(35f, 35f, 49f, 47f, paint); paint.style = Paint.Style.STROKE
            }
            "capture" -> {
                poly(false, false, 23f, 10f, 10f, 10f, 10f, 23f); poly(false, false, 41f, 10f, 54f, 10f, 54f, 23f)
                poly(false, false, 10f, 41f, 10f, 54f, 23f, 54f); poly(false, false, 41f, 54f, 54f, 54f, 54f, 41f)
                canvas.drawCircle(32f, 32f, 7f, paint)
            }
            "play" -> { poly(true, true, 10f, 15f, 33f, 32f, 10f, 49f); fillRound(40f, 15f, 46f, 49f, 2f); fillRound(52f, 15f, 58f, 49f, 2f) }
            "playOnly" -> poly(true, true, 20f, 12f, 50f, 32f, 20f, 52f)
            "pause" -> { fillRound(17f, 12f, 27f, 52f, 3f); fillRound(37f, 12f, 47f, 52f, 3f) }
            "next" -> { poly(true, true, 12f, 14f, 40f, 32f, 12f, 50f); fillRound(44f, 14f, 51f, 50f, 2f) }
            "previous" -> { poly(true, true, 52f, 14f, 24f, 32f, 52f, 50f); fillRound(13f, 14f, 20f, 50f, 2f) }
            "mute" -> { speaker(); line(44f, 24f, 57f, 40f); line(57f, 24f, 44f, 40f) }
            "minus" -> { speaker(); line(43f, 32f, 59f, 32f) }
            "plus" -> { speaker(); line(43f, 32f, 59f, 32f); line(51f, 24f, 51f, 40f) }
            "speaker" -> { speaker(); canvas.drawArc(34f, 20f, 50f, 44f, -55f, 110f, false, paint); canvas.drawArc(34f, 10f, 60f, 54f, -55f, 110f, false, paint) }
            "mic", "micOff" -> {
                canvas.drawRoundRect(22f, 6f, 42f, 38f, 10f, 10f, paint)
                canvas.drawArc(13f, 16f, 51f, 46f, 0f, 180f, false, paint)
                line(32f, 46f, 32f, 56f); line(22f, 56f, 42f, 56f)
                if (kind == "micOff") { paint.color = cut; paint.strokeWidth = 9f; line(10f, 8f, 54f, 56f); paint.color = ink; paint.strokeWidth = 5f; line(10f, 8f, 54f, 56f) }
            }
            "folder" -> poly(true, false, 7f, 14f, 24f, 14f, 30f, 21f, 57f, 21f, 57f, 51f, 7f, 51f)
            "keyboard" -> {
                canvas.drawRoundRect(4f, 15f, 60f, 49f, 6f, 6f, paint)
                paint.style = Paint.Style.FILL
                for (row in 0..1) for (col in 0..4) canvas.drawRect(11f + col * 9.5f, 22f + row * 8f, 15f + col * 9.5f, 26f + row * 8f, paint)
                paint.style = Paint.Style.STROKE; line(20f, 42f, 44f, 42f)
            }
            "sequence" -> {
                canvas.drawRoundRect(4f, 6f, 22f, 24f, 4f, 4f, paint); canvas.drawRoundRect(23f, 23f, 41f, 41f, 4f, 4f, paint)
                fillRound(42f, 40f, 60f, 58f, 4f)
                poly(false, false, 22f, 15f, 32f, 15f, 32f, 23f); poly(false, false, 41f, 32f, 51f, 32f, 51f, 40f)
            }
            "ram" -> {
                canvas.drawRoundRect(5f, 17f, 59f, 45f, 3f, 3f, paint)
                for (v in listOf(15f, 29f, 43f)) canvas.drawRect(v, 23f, v + 6f, 37f, paint)
                var v = 12; while (v <= 52) { line(v.toFloat(), 46f, v.toFloat(), 52f); v += 8 }
            }
            "cpu" -> { canvas.drawRoundRect(15f, 15f, 49f, 49f, 3f, 3f, paint); for (v in listOf(22f, 32f, 42f)) { line(v, 7f, v, 15f); line(v, 49f, v, 57f); line(7f, v, 15f, v); line(49f, v, 57f, v) } }
            "gpu" -> { canvas.drawRoundRect(7f, 14f, 57f, 48f, 3f, 3f, paint); canvas.drawCircle(23f, 31f, 9f, paint); canvas.drawCircle(44f, 31f, 9f, paint); line(13f, 49f, 13f, 56f) }
            "broom" -> {
                line(46f, 6f, 29f, 32f)
                path.reset(); path.moveTo(18f, 29f); path.lineTo(38f, 40f); path.lineTo(29f, 57f); path.quadTo(13f, 54f, 5f, 44f); path.close()
                paint.style = Paint.Style.FILL; canvas.drawPath(path, paint)
                paint.color = cut; paint.style = Paint.Style.STROKE; paint.strokeWidth = 2.5f
                line(17f, 39f, 12f, 47f); line(24f, 43f, 19f, 52f); line(31f, 46f, 26f, 55f)
                paint.color = ink; paint.strokeWidth = 5f
            }
            "edit" -> { poly(true, false, 10f, 43f, 42f, 11f, 53f, 22f, 21f, 54f, 9f, 55f); line(35f, 18f, 46f, 29f) }
            "add" -> { line(32f, 14f, 32f, 50f); line(14f, 32f, 50f, 32f) }
            "usb" -> {
                line(32f, 6f, 32f, 48f); paint.style = Paint.Style.FILL; canvas.drawCircle(32f, 53f, 6f, paint); canvas.drawRect(13f, 10f, 23f, 20f, paint); paint.style = Paint.Style.STROKE
                poly(false, false, 32f, 34f, 18f, 26f, 18f, 20f); poly(false, false, 32f, 40f, 46f, 32f, 46f, 24f); canvas.drawCircle(46f, 19f, 4.5f, paint)
            }
            "layers" -> { poly(true, false, 32f, 8f, 58f, 21f, 32f, 34f, 6f, 21f); poly(false, false, 6f, 32f, 32f, 45f, 58f, 32f); poly(false, false, 6f, 43f, 32f, 56f, 58f, 43f) }
            "chevronLeft" -> poly(false, false, 40f, 12f, 20f, 32f, 40f, 52f)
            "chevronRight" -> poly(false, false, 24f, 12f, 44f, 32f, 24f, 52f)
            "chevronDown" -> poly(false, false, 14f, 24f, 32f, 42f, 50f, 24f)
            "check" -> poly(false, false, 12f, 34f, 27f, 48f, 53f, 17f)
            "cross" -> { line(16f, 16f, 48f, 48f); line(48f, 16f, 16f, 48f) }
            "warning" -> { poly(true, false, 32f, 7f, 59f, 55f, 5f, 55f); line(32f, 24f, 32f, 38f); paint.style = Paint.Style.FILL; canvas.drawCircle(32f, 46f, 3.5f, paint); paint.style = Paint.Style.STROKE }
            "question" -> {
                canvas.drawArc(20f, 8f, 44f, 32f, 180f, 250f, false, paint); line(32f, 32f, 32f, 40f)
                paint.style = Paint.Style.FILL; canvas.drawCircle(32f, 50f, 3.5f, paint); paint.style = Paint.Style.STROKE
            }
            "clock" -> { canvas.drawCircle(32f, 32f, 24f, paint); poly(false, false, 32f, 18f, 32f, 32f, 42f, 40f) }
            "trash" -> { line(10f, 16f, 54f, 16f); poly(false, false, 24f, 16f, 26f, 8f, 38f, 8f, 40f, 16f); poly(false, false, 16f, 16f, 20f, 56f, 44f, 56f, 48f, 16f) }
            "refresh" -> { canvas.drawArc(10f, 10f, 54f, 54f, 30f, 290f, false, paint); poly(true, true, 56f, 8f, 56f, 26f, 40f, 22f) }
            "shuffle" -> {
                path.reset(); path.moveTo(6f, 18f); path.lineTo(16f, 18f); path.cubicTo(32f, 18f, 32f, 46f, 48f, 46f); path.lineTo(54f, 46f); canvas.drawPath(path, paint)
                path.reset(); path.moveTo(6f, 46f); path.lineTo(16f, 46f); path.cubicTo(32f, 46f, 32f, 18f, 48f, 18f); path.lineTo(54f, 18f); canvas.drawPath(path, paint)
                poly(false, false, 47f, 10f, 56f, 18f, 47f, 26f); poly(false, false, 47f, 38f, 56f, 46f, 47f, 54f)
            }
            "repeat", "repeatOne" -> {
                canvas.drawRoundRect(8f, 16f, 56f, 48f, 12f, 12f, paint)
                paint.color = cut; paint.strokeWidth = 9f; line(26f, 16f, 36f, 16f); paint.color = ink; paint.strokeWidth = 5f
                poly(false, false, 30f, 9f, 37f, 16f, 30f, 23f)
                if (kind == "repeatOne") { paint.style = Paint.Style.FILL; canvas.drawCircle(32f, 32f, 9f, paint); paint.style = Paint.Style.STROKE; paint.color = cut; paint.strokeWidth = 3.5f; line(32f, 27f, 32f, 37f); paint.color = ink; paint.strokeWidth = 5f }
            }
            "heart", "heartFill" -> {
                path.reset(); path.moveTo(32f, 54f); path.cubicTo(6f, 38f, 4f, 22f, 14f, 14f); path.cubicTo(22f, 8f, 30f, 12f, 32f, 20f)
                path.cubicTo(34f, 12f, 42f, 8f, 50f, 14f); path.cubicTo(60f, 22f, 58f, 38f, 32f, 54f); path.close()
                paint.style = if (kind == "heartFill") Paint.Style.FILL else Paint.Style.STROKE; canvas.drawPath(path, paint); paint.style = Paint.Style.STROKE
            }
            "search" -> { canvas.drawCircle(27f, 27f, 17f, paint); line(40f, 40f, 56f, 56f) }
            "queue" -> { line(8f, 16f, 44f, 16f); line(8f, 30f, 44f, 30f); line(8f, 44f, 28f, 44f); poly(true, true, 38f, 38f, 56f, 47f, 38f, 56f) }
            "queueAdd" -> { line(8f, 18f, 38f, 18f); line(8f, 32f, 38f, 32f); line(8f, 46f, 26f, 46f); line(46f, 34f, 46f, 58f); line(34f, 46f, 58f, 46f) }
            "equalizer" -> { fillRound(10f, 26f, 20f, 54f, 3f); fillRound(27f, 12f, 37f, 54f, 3f); fillRound(44f, 32f, 54f, 54f, 3f) }
            "openPage" -> { canvas.drawRoundRect(8f, 8f, 56f, 56f, 10f, 10f, paint); poly(false, false, 26f, 20f, 40f, 32f, 26f, 44f) }
            else -> { // "app", "auto" and anything unknown: application grid
                canvas.drawRoundRect(8f, 8f, 28f, 28f, 5f, 5f, paint); canvas.drawRoundRect(36f, 8f, 56f, 28f, 5f, 5f, paint)
                canvas.drawRoundRect(8f, 36f, 28f, 56f, 5f, 5f, paint); fillRound(36f, 36f, 56f, 56f, 5f)
            }
        }
        canvas.restore()
    }
}

/** Single icon view used in rails, footers and sheet rows. */
internal class StudioGlyph(context: Context, kind: String, ink: Int = Color.WHITE) : View(context) {
    var kind: String by Delegates.observable(kind) { _, old, new -> if (old != new) invalidate() }
    var ink: Int by Delegates.observable(ink) { _, old, new -> if (old != new) invalidate() }
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO }
    override fun onDraw(canvas: Canvas) {
        val w = width - paddingLeft - paddingRight; val h = height - paddingTop - paddingBottom
        val size = minOf(w, h).toFloat()
        StudioIcons.draw(canvas, kind, paddingLeft + (w - size) / 2, paddingTop + (h - size) / 2, size, ink, paint)
    }
}

/**
 * Lazily fetched host icons (/v2/icon/{id}). LRU of 64 bitmaps, ≤128 px, network strictly on a worker thread.
 * Views subscribe while attached so a finished download repaints only interested views.
 */
internal class StudioIconCache(private val main: Handler) {
    private val cache = LruCache<String, Bitmap>(64)
    private val missing = LinkedHashSet<String>()
    private val retryAfter = HashMap<String, Long>()
    private val pending = HashSet<String>()
    private val listeners = ArrayList<(String) -> Unit>()
    private val worker: ExecutorService = Executors.newSingleThreadExecutor()
    @Volatile var api: Api? = null
    @Volatile private var closed = false

    fun addListener(listener: (String) -> Unit) { listeners.add(listener) }
    fun removeListener(listener: (String) -> Unit) { listeners.remove(listener) }

    /** Main thread. Returns the cached bitmap or schedules a fetch and returns null (caller draws the vector placeholder). */
    fun get(id: String?): Bitmap? {
        if (id == null || closed) return null
        cache.get(id)?.let { return it }
        request(id)
        return null
    }

    private fun request(id: String) {
        // Bounded queue: one page (≤18 tiles) plus one screen of app search results (≤40 rows).
        if (!StudioRules.isId(id) || id in pending || id in missing || pending.size >= 64) return
        if ((retryAfter[id] ?: 0L) > SystemClock.elapsedRealtime()) return
        val client = api ?: return
        pending.add(id)
        try {
            worker.execute {
                var fetched: Bitmap? = null
                var notFound = false
                try { fetched = fetch(client, id) } catch (ex: ApiError) { notFound = ex.status == 404 } catch (_: Exception) { }
                val bitmap = fetched
                val absent = notFound
                main.post {
                    pending.remove(id)
                    if (closed) return@post
                    when {
                        bitmap != null -> cache.put(id, bitmap)
                        absent -> { missing.add(id); if (missing.size > 256) missing.remove(missing.first()) }
                        else -> retryAfter[id] = SystemClock.elapsedRealtime() + 30_000L
                    }
                    if (bitmap != null || absent) listeners.toList().forEach { it(id) }
                }
            }
        } catch (_: java.util.concurrent.RejectedExecutionException) { pending.remove(id) }
    }

    private fun fetch(client: Api, id: String): Bitmap? {
        val json = JSONObject(client.request("/v2/icon/$id", maxBytes = 512 * 1024))
        val encoded = json.opt("png") as? String ?: return null
        if (encoded.length > 400_000) return null
        val bytes = Base64.decode(encoded, Base64.DEFAULT)
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
        if (bounds.outWidth !in 1..1024 || bounds.outHeight !in 1..1024) return null
        var sample = 1
        while (maxOf(bounds.outWidth, bounds.outHeight) / (sample * 2) >= 128) sample *= 2
        return BitmapFactory.decodeByteArray(bytes, 0, bytes.size, BitmapFactory.Options().apply { inSampleSize = sample })
    }

    /** After a reconnect transient failures may be retried immediately. */
    fun resetFailures() { retryAfter.clear() }

    fun close() {
        closed = true; listeners.clear(); worker.shutdownNow(); cache.evictAll(); missing.clear(); pending.clear()
    }
}

internal enum class TileFeedback { NONE, SENDING, SUCCESS, ERROR, UNKNOWN }

/** One deck tile drawn natively; layout adapts to 1×1, wide and large spans. */
internal class StudioTileView(context: Context, private val icons: StudioIconCache) : View(context) {
    var tile: StudioTile? by redraw(null)
    var caption: String by redraw("")
    var editing: Boolean by redraw(false)
    var offline: Boolean by redraw(false)
    var unavailable: Boolean by redraw(false)
    var feedback: TileFeedback by redraw(TileFeedback.NONE)
    /** Empty cell; [editing] decides whether the add mark is prominent. */
    var ghost: Boolean by redraw(false)
    /** The tile's app has a phone page; drawn as a small badge in the top-right corner. */
    var hasPage: Boolean by redraw(false)

    private val density = resources.displayMetrics.density
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val bitmapPaint = Paint(Paint.ANTI_ALIAS_FLAG or Paint.FILTER_BITMAP_FLAG)
    private val rect = RectF()
    private val dash = DashPathEffect(floatArrayOf(6f * density, 5f * density), 0f)
    private val iconListener: (String) -> Unit = { id -> if (tile?.let { StudioIcons.remoteId(it) } == id) invalidate() }

    private fun <T> redraw(initial: T) = Delegates.observable(initial) { _, old, new -> if (old != new) invalidate() }

    init { isClickable = true; isFocusable = true; minimumHeight = (48 * density).toInt(); minimumWidth = (48 * density).toInt() }

    override fun onAttachedToWindow() { super.onAttachedToWindow(); icons.addListener(iconListener) }
    override fun onDetachedFromWindow() { icons.removeListener(iconListener); super.onDetachedFromWindow() }

    override fun drawableStateChanged() {
        super.drawableStateChanged()
        val scale = if (isPressed) 0.965f else 1f
        animate().scaleX(scale).scaleY(scale).setDuration(80).start()
        invalidate()
    }

    private fun dp(v: Float) = v * density

    override fun onDraw(canvas: Canvas) {
        val w = width.toFloat(); val h = height.toFloat(); val radius = dp(12f)
        paint.pathEffect = null; paint.shader = null; paint.alpha = 255
        rect.set(dp(1f), dp(1f), w - dp(1f), h - dp(1f))
        val current = tile
        if (ghost || current == null) {
            paint.style = Paint.Style.STROKE; paint.strokeWidth = dp(1.5f); paint.pathEffect = dash
            paint.color = if (editing) DeckColors.mint else StudioPalette.line
            canvas.drawRoundRect(rect, radius, radius, paint); paint.pathEffect = null
            if (editing || isPressed || isFocused) {
                val s = minOf(w, h) * 0.30f
                StudioIcons.draw(canvas, "add", (w - s) / 2, (h - s) / 2, s, if (editing) DeckColors.mint else StudioPalette.muted, paint)
            }
            drawFocus(canvas, radius)
            return
        }
        val fill = StudioPalette.fill(current.color); val ink = StudioPalette.ink(current.color)
        paint.style = Paint.Style.FILL; paint.color = fill
        canvas.drawRoundRect(rect, radius, radius, paint)
        // Flat surface with a hairline highlight for edge definition on dark navy.
        paint.style = Paint.Style.STROKE; paint.strokeWidth = dp(1f); paint.color = Color.argb(46, 255, 255, 255)
        canvas.drawRoundRect(rect, radius, radius, paint)

        val bitmap = icons.get(StudioIcons.remoteId(current))
        val vector = StudioIcons.vectorFor(current)
        val large = current.width >= 2 && current.height >= 2
        val wide = !large && current.width >= 2 && w > h * 1.7f
        val pad = dp(10f)
        when {
            large -> {
                val disc = minOf(h * 0.46f, w * 0.30f, dp(84f))
                val cx = pad + disc / 2 + dp(4f); val cy = h / 2
                paint.style = Paint.Style.FILL; paint.color = Color.argb(48, 0, 0, 0)
                canvas.drawCircle(cx, cy, disc / 2, paint)
                drawIcon(canvas, bitmap, vector, cx - disc * 0.32f, cy - disc * 0.32f, disc * 0.64f, ink)
                val textLeft = cx + disc / 2 + dp(14f); val textWidth = w - textLeft - pad
                val titleSize = minOf(dp(22f), h * 0.17f)
                val lines = wrap(current.label, textWidth, titleSize, 2)
                val captionSize = dp(12f)
                val block = lines.size * titleSize * 1.12f + (if (caption.isNotEmpty()) captionSize * 1.6f else 0f)
                var y = cy - block / 2 + titleSize
                paint.color = ink; paint.textAlign = Paint.Align.LEFT
                lines.forEach { canvas.drawText(it, textLeft, y, paint); y += titleSize * 1.12f }
                if (caption.isNotEmpty()) {
                    textPaint(captionSize, false); paint.color = withAlpha(ink, 190)
                    canvas.drawText(ellipsize(caption, textWidth), textLeft, y + captionSize * 0.35f, paint)
                }
            }
            wide -> {
                val size = minOf(h * 0.44f, dp(30f))
                drawIcon(canvas, bitmap, vector, pad + dp(4f), (h - size) / 2, size, ink)
                val textLeft = pad + dp(4f) + size + dp(10f); val textWidth = w - textLeft - pad
                val titleSize = minOf(dp(15f), h * 0.22f)
                val lines = wrap(current.label, textWidth, titleSize, 2)
                var y = h / 2 - (lines.size - 1) * titleSize * 0.56f + titleSize * 0.36f
                paint.color = ink; paint.textAlign = Paint.Align.LEFT
                lines.forEach { canvas.drawText(it, textLeft, y, paint); y += titleSize * 1.12f }
            }
            else -> {
                val titleSize = minOf(dp(13f), h * 0.17f)
                val maxLines = if (h > dp(78f)) 2 else 1
                val lines = wrap(current.label, w - pad * 1.2f, titleSize, maxLines)
                val textBlock = lines.size * titleSize * 1.1f
                val size = minOf(h - textBlock - dp(22f), w * 0.42f, dp(34f)).coerceAtLeast(dp(16f))
                val top = (h - size - textBlock - dp(6f)) / 2
                drawIcon(canvas, bitmap, vector, (w - size) / 2, top, size, ink)
                var y = top + size + dp(6f) + titleSize * 0.92f
                paint.color = ink; paint.textAlign = Paint.Align.CENTER
                lines.forEach { canvas.drawText(it, w / 2, y, paint); y += titleSize * 1.1f }
            }
        }
        drawBadge(canvas, current, w)
        if (hasPage && !editing && !unavailable && feedback == TileFeedback.NONE) {
            // Page marker: the tile opens this app's control page on the phone.
            val s = dp(14f); val x = w - s - dp(8f); val y = dp(8f)
            paint.style = Paint.Style.FILL; paint.color = Color.argb(70, 0, 0, 0)
            canvas.drawRoundRect(x - dp(3f), y - dp(3f), x + s + dp(3f), y + s + dp(3f), dp(6f), dp(6f), paint)
            StudioIcons.draw(canvas, "openPage", x, y, s, ink, paint, fill)
        }
        if (offline) { paint.style = Paint.Style.FILL; paint.color = Color.argb(120, 7, 14, 36); canvas.drawRoundRect(rect, radius, radius, paint) }
        if (isPressed) { paint.style = Paint.Style.FILL; paint.color = Color.argb(44, 255, 255, 255); canvas.drawRoundRect(rect, radius, radius, paint) }
        drawFocus(canvas, radius)
        if (feedback == TileFeedback.SENDING) postInvalidateOnAnimation()
    }

    private fun drawFocus(canvas: Canvas, radius: Float) {
        if (!isFocused) return
        paint.style = Paint.Style.STROKE; paint.strokeWidth = dp(2.5f); paint.color = DeckColors.mint; paint.pathEffect = null
        canvas.drawRoundRect(rect, radius, radius, paint)
    }

    private fun drawIcon(canvas: Canvas, bitmap: Bitmap?, vector: String, x: Float, y: Float, size: Float, ink: Int) {
        if (bitmap != null) { rect.set(x, y, x + size, y + size); canvas.drawBitmap(bitmap, null, rect, bitmapPaint); rect.set(dp(1f), dp(1f), width - dp(1f), height - dp(1f)) }
        else StudioIcons.draw(canvas, vector, x, y, size, ink, paint, StudioPalette.fill(tile?.color ?: "navy"))
        textPaint(0f, true)
    }

    private fun drawBadge(canvas: Canvas, current: StudioTile, w: Float) {
        val r = dp(9f); val cx = w - dp(13f); val cy = dp(13f)
        fun disc(color: Int) { paint.style = Paint.Style.FILL; paint.color = color; canvas.drawCircle(cx, cy, r, paint) }
        fun mark(kind: String, ink: Int) = StudioIcons.draw(canvas, kind, cx - r * 0.62f, cy - r * 0.62f, r * 1.24f, ink, paint)
        when {
            feedback == TileFeedback.SENDING -> {
                disc(Color.argb(150, 7, 14, 36))
                paint.style = Paint.Style.STROKE; paint.strokeWidth = dp(2f); paint.color = Color.WHITE; paint.strokeCap = Paint.Cap.ROUND
                val angle = (SystemClock.uptimeMillis() % 900L) / 900f * 360f
                canvas.drawArc(cx - r * 0.6f, cy - r * 0.6f, cx + r * 0.6f, cy + r * 0.6f, angle, 260f, false, paint)
            }
            feedback == TileFeedback.SUCCESS -> { disc(DeckColors.mint); mark("check", DeckColors.background) }
            feedback == TileFeedback.ERROR -> { disc(DeckColors.coral); mark("cross", Color.WHITE) }
            feedback == TileFeedback.UNKNOWN -> { disc(StudioPalette.amber); mark("question", DeckColors.background) }
            editing -> { disc(Color.argb(170, 7, 14, 36)); mark("edit", Color.WHITE) }
            unavailable -> { disc(StudioPalette.amber); mark("warning", DeckColors.background) }
            current.action.kind == "none" -> {
                paint.style = Paint.Style.STROKE; paint.strokeWidth = dp(1.4f); paint.color = withAlpha(StudioPalette.ink(current.color), 150)
                canvas.drawCircle(cx, cy, r * 0.75f, paint); mark("add", withAlpha(StudioPalette.ink(current.color), 170))
            }
        }
    }

    private fun withAlpha(color: Int, alpha: Int) = Color.argb(alpha, Color.red(color), Color.green(color), Color.blue(color))

    private fun textPaint(size: Float, bold: Boolean) {
        paint.style = Paint.Style.FILL; paint.typeface = if (bold) Typeface.DEFAULT_BOLD else Typeface.DEFAULT
        if (size > 0f) paint.textSize = size
    }

    private fun ellipsize(value: String, width: Float): String {
        if (paint.measureText(value) <= width) return value
        var end = value.length
        while (end > 1 && paint.measureText(value, 0, end) + paint.measureText("…") > width) end--
        return value.substring(0, end).trimEnd() + "…"
    }

    /** Greedy word wrap with an ellipsis on the last permitted line; long words break by characters. */
    private fun wrap(value: String, width: Float, size: Float, maxLines: Int): List<String> {
        textPaint(size, true)
        if (width <= 0f) return emptyList()
        val lines = ArrayList<String>(); var current = ""
        val queue = ArrayDeque(value.trim().split(Regex("\\s+")).filter { it.isNotEmpty() })
        while (queue.isNotEmpty()) {
            val word = queue.removeFirst()
            val candidate = if (current.isEmpty()) word else "$current $word"
            if (paint.measureText(candidate) <= width) { current = candidate; continue }
            if (current.isEmpty()) {
                var end = word.length
                while (end > 1 && paint.measureText(word, 0, end) > width) end--
                current = word.substring(0, end)
                val rest = word.substring(end)
                if (rest.isNotEmpty()) queue.addFirst(rest)
            } else queue.addFirst(word)
            lines.add(current); current = ""
            if (lines.size == maxLines) {
                if (queue.isNotEmpty()) lines[lines.lastIndex] = ellipsize(lines.last() + " " + queue.joinToString(" "), width)
                return lines
            }
        }
        if (current.isNotEmpty()) lines.add(current)
        return lines.take(maxLines)
    }
}

/** 6×3 cell layout honouring host spans, with a horizontal swipe for page changes. */
internal class StudioGrid(context: Context) : ViewGroup(context) {
    class Cell(val column: Int, val row: Int, val spanX: Int, val spanY: Int) : ViewGroup.LayoutParams(0, 0)

    private val density = resources.displayMetrics.density
    var gap: Int = (6 * density).toInt()
    var onSwipe: ((Int) -> Unit)? = null
    private val slop = ViewConfiguration.get(context).scaledTouchSlop
    private var downX = 0f
    private var downY = 0f
    private var swiping = false

    private fun cellWidth(total: Int) = (total - paddingLeft - paddingRight - gap * (StudioRules.COLUMNS - 1)) / StudioRules.COLUMNS.toFloat()
    private fun cellHeight(total: Int) = (total - paddingTop - paddingBottom - gap * (StudioRules.ROWS - 1)) / StudioRules.ROWS.toFloat()

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val w = MeasureSpec.getSize(widthMeasureSpec); val h = MeasureSpec.getSize(heightMeasureSpec)
        setMeasuredDimension(w, h)
        val cw = cellWidth(w); val ch = cellHeight(h)
        for (i in 0 until childCount) {
            val child = getChildAt(i); val cell = child.layoutParams as? Cell ?: continue
            val cwPx = (cell.spanX * cw + (cell.spanX - 1) * gap).roundToInt().coerceAtLeast(0)
            val chPx = (cell.spanY * ch + (cell.spanY - 1) * gap).roundToInt().coerceAtLeast(0)
            child.measure(MeasureSpec.makeMeasureSpec(cwPx, MeasureSpec.EXACTLY), MeasureSpec.makeMeasureSpec(chPx, MeasureSpec.EXACTLY))
        }
    }

    override fun onLayout(changed: Boolean, l: Int, t: Int, r: Int, b: Int) {
        val cw = cellWidth(r - l); val ch = cellHeight(b - t)
        for (i in 0 until childCount) {
            val child = getChildAt(i); val cell = child.layoutParams as? Cell ?: continue
            val left = (paddingLeft + cell.column * (cw + gap)).roundToInt()
            val top = (paddingTop + cell.row * (ch + gap)).roundToInt()
            val right = (paddingLeft + (cell.column + cell.spanX) * (cw + gap) - gap).roundToInt()
            val bottom = (paddingTop + (cell.row + cell.spanY) * (ch + gap) - gap).roundToInt()
            child.layout(left, top, right, bottom)
        }
    }

    override fun checkLayoutParams(p: ViewGroup.LayoutParams?): Boolean = p is Cell
    override fun generateDefaultLayoutParams(): ViewGroup.LayoutParams = Cell(0, 0, 1, 1)
    override fun generateLayoutParams(p: ViewGroup.LayoutParams?): ViewGroup.LayoutParams = (p as? Cell) ?: Cell(0, 0, 1, 1)
    override fun shouldDelayChildPressedState(): Boolean = false

    override fun onInterceptTouchEvent(ev: MotionEvent): Boolean {
        when (ev.actionMasked) {
            MotionEvent.ACTION_DOWN -> { downX = ev.x; downY = ev.y; swiping = false }
            MotionEvent.ACTION_MOVE -> {
                val dx = ev.x - downX; val dy = ev.y - downY
                if (!swiping && onSwipe != null && abs(dx) > slop * 2 && abs(dx) > abs(dy) * 1.5f) swiping = true
            }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> if (!swiping) return false
        }
        return swiping
    }

    override fun onTouchEvent(ev: MotionEvent): Boolean {
        when (ev.actionMasked) {
            MotionEvent.ACTION_DOWN -> { downX = ev.x; downY = ev.y }
            MotionEvent.ACTION_UP -> {
                val dx = ev.x - downX
                if (abs(dx) > 56 * density && abs(dx) > abs(ev.y - downY)) onSwipe?.invoke(if (dx < 0) 1 else -1)
                swiping = false
            }
            MotionEvent.ACTION_CANCEL -> swiping = false
        }
        return true
    }
}

internal class StudioChartSeries(val name: String, val color: Int, val values: List<Double?>)

/** Minimal line chart for real history samples; null values leave gaps, never zeros. */
internal class StudioLineChart(context: Context) : View(context) {
    private val density = resources.displayMetrics.density
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val path = Path()
    private val rect = RectF()
    private var series: List<StudioChartSeries> = emptyList()
    private var fixedMax: Double? = 100.0
    private var unit = "%"
    private var leftLabel = ""
    private var rightLabel = ""
    private var overlay: String? = null
    var emptyText = "Henüz geçmiş ölçüm yok"

    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_YES }

    fun set(series: List<StudioChartSeries>, fixedMax: Double?, unit: String, leftLabel: String, rightLabel: String, overlay: String?) {
        this.series = series; this.fixedMax = fixedMax; this.unit = unit; this.leftLabel = leftLabel; this.rightLabel = rightLabel; this.overlay = overlay
        val summary = series.joinToString(". ") { s -> "${s.name}: " + (s.values.lastOrNull { it != null }?.let { "son ${SensorMath.format(it)} $unit" } ?: "veri yok") }
        contentDescription = (if (overlay != null) "$overlay. " else "") + summary
        invalidate()
    }

    private fun dp(v: Float) = v * density

    override fun onDraw(canvas: Canvas) {
        val w = width.toFloat(); val h = height.toFloat()
        paint.style = Paint.Style.FILL; paint.color = StudioPalette.panel; paint.pathEffect = null
        rect.set(0f, 0f, w, h); canvas.drawRoundRect(rect, dp(12f), dp(12f), paint)
        val left = dp(38f); val right = w - dp(10f); val top = dp(24f); val bottom = h - dp(18f)
        val count = series.maxOfOrNull { it.values.size } ?: 0
        val all = series.flatMap { it.values }.filterNotNull()
        paint.textSize = dp(10.5f); paint.typeface = Typeface.DEFAULT
        if (count < 2 || all.isEmpty()) {
            paint.color = StudioPalette.muted; paint.textAlign = Paint.Align.CENTER
            canvas.drawText(overlay ?: emptyText, w / 2, h / 2, paint)
            return
        }
        val max = fixedMax ?: (all.maxOrNull()!! * 1.15).coerceAtLeast(10.0).let { Math.ceil(it / 10.0) * 10.0 }
        fun yOf(v: Double) = (bottom - (v.coerceIn(0.0, max) / max) * (bottom - top)).toFloat()
        fun xOf(i: Int) = left + (right - left) * i / (count - 1).toFloat()
        paint.strokeWidth = dp(1f)
        for (step in 0..2) {
            val v = max * step / 2.0; val y = yOf(v)
            paint.style = Paint.Style.STROKE; paint.color = StudioPalette.line; canvas.drawLine(left, y, right, y, paint)
            paint.style = Paint.Style.FILL; paint.color = StudioPalette.muted; paint.textAlign = Paint.Align.RIGHT
            canvas.drawText(String.format(Locale.getDefault(), "%.0f%s", v, unit), left - dp(5f), y + dp(3.5f), paint)
        }
        paint.textAlign = Paint.Align.LEFT; canvas.drawText(leftLabel, left, h - dp(5f), paint)
        paint.textAlign = Paint.Align.RIGHT; canvas.drawText(rightLabel, right, h - dp(5f), paint)
        var legendX = left
        series.forEach { s ->
            paint.style = Paint.Style.STROKE; paint.strokeWidth = dp(2.2f); paint.color = s.color; paint.strokeCap = Paint.Cap.ROUND; paint.strokeJoin = Paint.Join.ROUND
            path.reset(); var open = false
            s.values.forEachIndexed { i, v ->
                if (v == null) { open = false; return@forEachIndexed }
                if (!open) { path.moveTo(xOf(i), yOf(v)); open = true } else path.lineTo(xOf(i), yOf(v))
            }
            canvas.drawPath(path, paint)
            val lastIndex = s.values.indexOfLast { it != null }
            if (lastIndex >= 0) { paint.style = Paint.Style.FILL; canvas.drawCircle(xOf(lastIndex), yOf(s.values[lastIndex]!!), dp(3f), paint) }
            paint.style = Paint.Style.FILL; paint.textAlign = Paint.Align.LEFT; paint.textSize = dp(11f); paint.typeface = Typeface.DEFAULT_BOLD
            canvas.drawCircle(legendX + dp(4f), dp(12f), dp(4f), paint)
            val text = "${s.name} " + (s.values.lastOrNull { it != null }?.let { "${SensorMath.format(it)}$unit" } ?: "—")
            paint.color = Color.WHITE; canvas.drawText(text, legendX + dp(12f), dp(16f), paint)
            legendX += dp(20f) + paint.measureText(text)
            paint.textSize = dp(10.5f); paint.typeface = Typeface.DEFAULT
        }
        overlay?.let {
            paint.style = Paint.Style.FILL; paint.color = Color.argb(185, 7, 14, 36); canvas.drawRoundRect(rect, dp(12f), dp(12f), paint)
            paint.color = DeckColors.coral; paint.textAlign = Paint.Align.CENTER; paint.textSize = dp(13f); paint.typeface = Typeface.DEFAULT_BOLD
            canvas.drawText(it, w / 2, h / 2, paint)
        }
    }
}

/** Miniature of one page's real tile rectangles, used in the page chooser. */
internal class StudioPageThumb(context: Context, private val page: StudioPage) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val rect = RectF()
    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO }
    override fun onDraw(canvas: Canvas) {
        val w = width.toFloat(); val h = height.toFloat(); val gap = w * 0.02f
        paint.color = StudioPalette.background; rect.set(0f, 0f, w, h); canvas.drawRoundRect(rect, w * 0.05f, w * 0.05f, paint)
        val cw = (w - gap) / StudioRules.COLUMNS; val ch = (h - gap) / StudioRules.ROWS
        page.tiles.forEach { t ->
            paint.color = StudioPalette.fill(t.color)
            rect.set(gap + t.column * cw, gap + t.row * ch, gap + (t.column + t.width) * cw - gap, gap + (t.row + t.height) * ch - gap)
            canvas.drawRoundRect(rect, cw * 0.12f, cw * 0.12f, paint)
        }
    }
}

/** Application row icon: host bitmap when available, otherwise the vector placeholder. */
internal class StudioAppIcon(context: Context, private val icons: StudioIconCache, private val appId: String?, private val fallback: String = "app") : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG or Paint.FILTER_BITMAP_FLAG)
    private val rect = RectF()
    private val listener: (String) -> Unit = { id -> if (id == appId) invalidate() }
    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO }
    override fun onAttachedToWindow() { super.onAttachedToWindow(); icons.addListener(listener) }
    override fun onDetachedFromWindow() { icons.removeListener(listener); super.onDetachedFromWindow() }
    override fun onDraw(canvas: Canvas) {
        val size = minOf(width, height).toFloat(); val x = (width - size) / 2; val y = (height - size) / 2
        val bitmap = icons.get(appId)
        if (bitmap != null) { rect.set(x, y, x + size, y + size); canvas.drawBitmap(bitmap, null, rect, paint) }
        else StudioIcons.draw(canvas, fallback, x + size * 0.1f, y + size * 0.1f, size * 0.8f, StudioPalette.muted, paint)
    }
}

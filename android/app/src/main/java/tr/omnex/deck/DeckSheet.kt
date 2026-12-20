package tr.omnex.deck

import android.app.Activity
import android.app.Dialog
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.graphics.Typeface
import android.graphics.drawable.ColorDrawable
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.InsetDrawable
import android.graphics.drawable.StateListDrawable
import android.text.InputFilter
import android.text.InputType
import android.text.TextUtils
import android.util.TypedValue
import android.view.Gravity
import android.view.KeyEvent
import android.view.View
import android.view.WindowManager
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView

internal const val MATCH = -1
internal const val WRAP = -2

internal enum class Tone { NEUTRAL, PRIMARY, DANGER, QUIET }

/** Opens a sheet and registers it for lifecycle cleanup; implemented by MainActivity. */
internal typealias Presenter = (DeckSheet) -> Unit

/**
 * Sizing and surface tokens shared by every secondary window. Colours come only from [DeckColors].
 * Body copy uses sp so it follows the system font size; fixed chrome (header, tabs, buttons) uses dp
 * so it can never grow beyond its 48dp touch row.
 */
internal class DeckStyle(val context: Context) {
    private val density = context.resources.displayMetrics.density
    fun dp(value: Int): Int = (value * density + 0.5f).toInt()

    fun surface(color: Int = DeckColors.navy, radius: Int = 12, stroke: Int? = null, strokeWidth: Int = 2): GradientDrawable =
        GradientDrawable().apply {
            setColor(color); cornerRadius = dp(radius).toFloat()
            if (stroke != null) setStroke(dp(strokeWidth), stroke)
        }

    fun pressable(fill: Int, stroke: Int? = null, radius: Int = 12, strokeWidth: Int = 2): Drawable = StateListDrawable().apply {
        addState(intArrayOf(android.R.attr.state_pressed), surface(lighter(fill), radius, stroke, strokeWidth))
        addState(intArrayOf(android.R.attr.state_focused), surface(fill, radius, stroke ?: DeckColors.mint, strokeWidth))
        addState(intArrayOf(), surface(fill, radius, stroke, strokeWidth))
    }

    private fun lighter(color: Int): Int {
        if (Color.alpha(color) == 0) return Color.argb(48, 255, 255, 255)
        fun mix(channel: Int) = channel + ((255 - channel) * 0.18f).toInt()
        return Color.rgb(mix(Color.red(color)), mix(Color.green(color)), mix(Color.blue(color)))
    }

    fun text(value: CharSequence, size: Float = 14f, color: Int = Color.WHITE, bold: Boolean = false, maxLines: Int = 0, fixed: Boolean = false): TextView =
        TextView(context).apply {
            text = value
            setTextSize(if (fixed) TypedValue.COMPLEX_UNIT_DIP else TypedValue.COMPLEX_UNIT_SP, size)
            setTextColor(color)
            if (bold) typeface = Typeface.DEFAULT_BOLD
            if (maxLines == 1) setSingleLine()
            if (maxLines > 0) { this.maxLines = maxLines; ellipsize = TextUtils.TruncateAt.END }
        }

    /** Paragraph text with breathing room; used for explanations and list copy. */
    fun para(value: CharSequence, size: Float = 14f, color: Int = Color.WHITE, bold: Boolean = false): TextView =
        text(value, size, color, bold).apply { setPadding(0, dp(3), 0, dp(3)); setLineSpacing(0f, 1.1f) }

    fun note(value: CharSequence): TextView = para(value, 12f, DeckColors.muted)

    fun badge(value: String, color: Int = DeckColors.navy, ink: Int = Color.WHITE): TextView =
        text(value, 11f, ink, bold = true, maxLines = 1, fixed = true).apply {
            background = surface(color, 8); gravity = Gravity.CENTER; setPadding(dp(8), dp(3), dp(8), dp(3))
        }

    /** A 48dp tall text button. Header buttons draw a 40dp surface but keep the full 48dp touch target. */
    fun button(label: String, tone: Tone = Tone.NEUTRAL, header: Boolean = false, onClick: () -> Unit): DeckButton = DeckButton(context).apply {
        text = label; gravity = Gravity.CENTER; setSingleLine(); ellipsize = TextUtils.TruncateAt.END
        setTextSize(TypedValue.COMPLEX_UNIT_DIP, 15f); typeface = Typeface.DEFAULT_BOLD
        val fill = when (tone) { Tone.PRIMARY -> DeckColors.blue; Tone.DANGER -> DeckColors.coral; Tone.NEUTRAL -> DeckColors.navy; Tone.QUIET -> Color.TRANSPARENT }
        setTextColor(if (tone == Tone.QUIET) DeckColors.mint else Color.WHITE)
        val face = pressable(fill, if (tone == Tone.QUIET) DeckColors.navy else null)
        background = if (header) InsetDrawable(face, 0, dp(4), 0, dp(4)) else face
        minHeight = dp(48); minimumHeight = dp(48)
        if (header) { minWidth = dp(84); minimumWidth = dp(84) }
        setPadding(dp(14), 0, dp(14), 0)
        setOnClickListener { onClick() }
    }

    fun glyphButton(kind: String, description: String, onClick: () -> Unit): View = FrameLayout(context).apply {
        contentDescription = description; isClickable = true; isFocusable = true
        background = pressable(Color.TRANSPARENT, null, 24)
        addView(SheetGlyph(context, kind), FrameLayout.LayoutParams(dp(20), dp(20), Gravity.CENTER))
        setOnClickListener { onClick() }
    }

    /** Single-line text input that never switches to the landscape full-screen extract editor. */
    fun field(hint: String, maxLength: Int): EditText = EditText(context).apply {
        setSingleLine(); this.hint = hint; filters = arrayOf(InputFilter.LengthFilter(maxLength))
        inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
        imeOptions = EditorInfo.IME_ACTION_DONE or EditorInfo.IME_FLAG_NO_EXTRACT_UI or EditorInfo.IME_FLAG_NO_FULLSCREEN
        setTextColor(Color.WHITE); setHintTextColor(DeckColors.muted); setTextSize(TypedValue.COMPLEX_UNIT_SP, 18f)
        background = surface(DeckColors.navy, 12, DeckColors.blue)
        setPadding(dp(14), 0, dp(14), 0); minHeight = dp(52); minimumHeight = dp(52)
    }

    fun vertical(): LinearLayout = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL }
    fun horizontal(): LinearLayout = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL }
    fun card(): LinearLayout = vertical().apply { background = surface(DeckColors.navy, 14); setPadding(dp(12), dp(10), dp(12), dp(10)) }
    fun lp(width: Int, height: Int, weight: Float = 0f, top: Int = 0): LinearLayout.LayoutParams =
        LinearLayout.LayoutParams(width, height, weight).apply { topMargin = dp(top) }

    fun valueRow(name: String, value: String, valueColor: Int = Color.WHITE): View = horizontal().apply {
        minimumHeight = dp(34); setPadding(0, dp(3), 0, dp(3))
        addView(text(name, 14f, DeckColors.muted, maxLines = 2), LinearLayout.LayoutParams(0, WRAP, 1f))
        addView(text(value, 15f, valueColor, bold = true).apply { gravity = Gravity.END; setPadding(dp(8), 0, 0, 0) }, LinearLayout.LayoutParams(WRAP, WRAP))
        contentDescription = "$name: $value"
    }

    fun grid(cells: List<View>, columns: Int, cellHeight: Int): LinearLayout = vertical().apply {
        cells.chunked(columns).forEach { rowCells ->
            val row = horizontal()
            fun params() = LinearLayout.LayoutParams(0, cellHeight, 1f).apply { setMargins(dp(4), dp(4), dp(4), dp(4)) }
            rowCells.forEach { row.addView(it, params()) }
            repeat(columns - rowCells.size) { row.addView(View(context), params()) }
            addView(row, LinearLayout.LayoutParams(MATCH, WRAP))
        }
    }
}

internal class DeckButton(context: Context) : TextView(context) {
    init { isClickable = true; isFocusable = true }
    override fun setEnabled(enabled: Boolean) { super.setEnabled(enabled); alpha = if (enabled) 1f else 0.4f }
}

/** Small stroked glyphs the deck icon set does not contain (navigation, selection marks). */
internal class SheetGlyph(context: Context, private val kind: String, ink: Int = Color.WHITE) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = ink; style = Paint.Style.STROKE; strokeWidth = 6f; strokeCap = Paint.Cap.ROUND; strokeJoin = Paint.Join.ROUND
    }
    private val path = Path()
    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO }
    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width - paddingLeft - paddingRight; val h = height - paddingTop - paddingBottom
        val size = minOf(w, h).toFloat(); if (size <= 0f) return
        canvas.save(); canvas.translate(paddingLeft + (w - size) / 2, paddingTop + (h - size) / 2); canvas.scale(size / 64f, size / 64f)
        path.reset(); paint.style = Paint.Style.STROKE
        when (kind) {
            "back" -> { path.moveTo(40f, 8f); path.lineTo(16f, 32f); path.lineTo(40f, 56f) }
            "next" -> { path.moveTo(24f, 8f); path.lineTo(48f, 32f); path.lineTo(24f, 56f) }
            "close" -> { path.moveTo(12f, 12f); path.lineTo(52f, 52f); path.moveTo(52f, 12f); path.lineTo(12f, 52f) }
            "check" -> { path.moveTo(10f, 34f); path.lineTo(26f, 49f); path.lineTo(54f, 16f) }
            "radio" -> canvas.drawCircle(32f, 32f, 24f, paint)
            "radioOn" -> { canvas.drawCircle(32f, 32f, 24f, paint); paint.style = Paint.Style.FILL; canvas.drawCircle(32f, 32f, 12f, paint) }
        }
        canvas.drawPath(path, paint); canvas.restore()
    }
}

/** Option tile whose selection is shown by stroke, a check badge and the spoken label, never by colour alone. */
internal class ChoiceCell(context: Context, private val tokens: DeckStyle, private val cellFill: Int, private val cellAccent: Int = DeckColors.mint) : FrameLayout(context) {
    private val check = SheetGlyph(context, "check", DeckColors.background).apply {
        background = tokens.surface(cellAccent, 11); val inset = tokens.dp(4); setPadding(inset, inset, inset, inset)
    }
    init {
        isClickable = true; isFocusable = true
        addView(check, FrameLayout.LayoutParams(tokens.dp(22), tokens.dp(22), Gravity.TOP or Gravity.END).apply { setMargins(0, tokens.dp(4), tokens.dp(4), 0) })
        setChoice("", false)
    }
    fun setChoice(name: String, selected: Boolean) {
        isSelected = selected
        background = tokens.pressable(cellFill, if (selected) cellAccent else null, 12, 3)
        check.visibility = if (selected) View.VISIBLE else View.GONE
        check.bringToFront()
        contentDescription = if (selected) "$name, seçili" else name
    }
}

/** Equal-width 48dp tab strip with an underline marker for the active tab. */
internal class TabBar(context: Context, private val tokens: DeckStyle, labels: List<String>, private val onSelect: (Int) -> Unit) : LinearLayout(context) {
    private val titles = mutableListOf<TextView>()
    private val markers = mutableListOf<View>()
    var selectedTab = -1
        private set
    init {
        orientation = LinearLayout.HORIZONTAL
        background = tokens.surface(DeckColors.navy, 12)
        labels.forEachIndexed { index, name ->
            val cell = LinearLayout(context).apply {
                orientation = LinearLayout.VERTICAL; isClickable = true; isFocusable = true
                background = tokens.pressable(Color.TRANSPARENT, null, 12)
                setOnClickListener { select(index) }
            }
            val title = tokens.text(name, 16f, DeckColors.muted, bold = true, maxLines = 1, fixed = true).apply { gravity = Gravity.CENTER }
            val marker = View(context).apply { background = tokens.surface(DeckColors.blue, 2) }
            cell.addView(title, LinearLayout.LayoutParams(MATCH, 0, 1f))
            cell.addView(marker, LinearLayout.LayoutParams(MATCH, tokens.dp(3)).apply { setMargins(tokens.dp(18), 0, tokens.dp(18), tokens.dp(4)) })
            addView(cell, LinearLayout.LayoutParams(0, MATCH, 1f))
            titles.add(title); markers.add(marker)
        }
    }
    fun select(index: Int, notify: Boolean = true) {
        selectedTab = index
        titles.forEachIndexed { i, title ->
            title.setTextColor(if (i == index) Color.WHITE else DeckColors.muted)
            (title.parent as View).contentDescription = "${title.text} sekmesi" + if (i == index) ", seçili" else ""
        }
        markers.forEachIndexed { i, marker -> marker.visibility = if (i == index) View.VISIBLE else View.INVISIBLE }
        if (notify) onSelect(index)
    }
}

/** Miniature of the asymmetric main deck (2×2 left, wide key plus three keys right) drawn from local slot colours. */
internal class ProfileThumb(context: Context, private val slots: List<DeckSlot>) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val rect = RectF()
    init { importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO }
    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat(); val h = height.toFloat(); val gap = w * 0.025f; val radius = w * 0.05f
        paint.color = DeckColors.background; rect.set(0f, 0f, w, h); canvas.drawRoundRect(rect, radius, radius, paint)
        fun cell(index: Int, left: Float, top: Float, right: Float, bottom: Float) {
            paint.color = DeckColors.color(slots.getOrNull(index)?.palette ?: "navy")
            rect.set(left + gap, top + gap, right - gap, bottom - gap); canvas.drawRoundRect(rect, radius / 2, radius / 2, paint)
        }
        val split = w * 0.44f
        for (row in 0..1) for (col in 0..1) cell(row * 2 + col, col * split / 2, row * h / 2, (col + 1) * split / 2, (row + 1) * h / 2)
        val wide = h * 2.1f / 3.1f
        cell(4, split, 0f, w, wide)
        val third = (w - split) / 3
        for (i in 0..2) cell(5 + i, split + i * third, wide, split + (i + 1) * third, h)
    }
}

/**
 * Full-screen native window used for every secondary surface.
 *
 * The window deliberately does not carry FLAG_FULLSCREEN: Android ignores adjustResize for full-screen
 * windows, so the keyboard would cover the field and the save action. With the flag cleared the content
 * frame shrinks above the IME and [onHeightChanged] lets a sheet collapse optional parts.
 */
internal class DeckSheet(private val activity: Activity, title: String, subtitle: String = "", showClose: Boolean = true) {
    val style = DeckStyle(activity)
    private val dialog = Dialog(activity, android.R.style.Theme_Material_NoActionBar)
    private val root = LinearLayout(activity)
    private val titleView = style.text(title, 17f, Color.WHITE, bold = true, maxLines = 1, fixed = true)
    private val subtitleView = style.text(subtitle, 12f, DeckColors.muted, maxLines = 1, fixed = true)
    private val leading = FrameLayout(activity)
    private val actions = LinearLayout(activity)
    private val body = FrameLayout(activity)
    private val dismissActions = mutableListOf<() -> Unit>()
    /** Return true when the back press was handled; otherwise the sheet closes without side effects. */
    var onBack: (() -> Boolean)? = null
    var onHeightChanged: ((Int) -> Unit)? = null
    var keyboardOnOpen = false

    init {
        root.orientation = LinearLayout.VERTICAL; root.setBackgroundColor(DeckColors.background); root.fitsSystemWindows = true
        val header = LinearLayout(activity).apply { gravity = Gravity.CENTER_VERTICAL; setPadding(style.dp(2), 0, style.dp(6), 0) }
        header.addView(style.glyphButton("back", "Geri") { back() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)))
        leading.visibility = View.GONE
        header.addView(leading, LinearLayout.LayoutParams(style.dp(36), style.dp(36)).apply { setMargins(style.dp(2), 0, style.dp(4), 0) })
        val titles = LinearLayout(activity).apply { orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER_VERTICAL }
        titles.addView(titleView); titles.addView(subtitleView)
        subtitleView.visibility = if (subtitle.isBlank()) View.GONE else View.VISIBLE
        header.addView(titles, LinearLayout.LayoutParams(0, MATCH, 1f).apply { leftMargin = style.dp(4) })
        actions.gravity = Gravity.CENTER_VERTICAL
        header.addView(actions, LinearLayout.LayoutParams(WRAP, MATCH))
        if (showClose) header.addView(style.glyphButton("close", "Kapat") { dismiss() }, LinearLayout.LayoutParams(style.dp(48), style.dp(48)))
        root.addView(header, LinearLayout.LayoutParams(MATCH, style.dp(48)))
        root.addView(View(activity).apply { setBackgroundColor(DeckColors.navy) }, LinearLayout.LayoutParams(MATCH, style.dp(1)))
        root.addView(body, LinearLayout.LayoutParams(MATCH, 0, 1f))
        dialog.setContentView(root)
        dialog.setOnKeyListener { _, code, event ->
            if (code != KeyEvent.KEYCODE_BACK) false
            else { if (event.action == KeyEvent.ACTION_UP && !event.isCanceled) back(); true }
        }
        dialog.setOnDismissListener { dismissActions.toList().forEach { it() } }
        root.addOnLayoutChangeListener { _, _, top, _, bottom, _, oldTop, _, oldBottom ->
            val height = bottom - top
            // Visibility changes must not run inside the current layout pass.
            if (height != oldBottom - oldTop) root.post { onHeightChanged?.invoke(height) }
        }
    }

    val isShowing: Boolean get() = dialog.isShowing

    fun setTitle(value: String) { titleView.text = value; titleView.contentDescription = value }
    fun setSubtitle(value: String, color: Int = DeckColors.muted) {
        subtitleView.text = value; subtitleView.setTextColor(color)
        subtitleView.visibility = if (value.isBlank()) View.GONE else View.VISIBLE
    }
    fun setLeading(view: View?) {
        leading.removeAllViews()
        if (view == null) { leading.visibility = View.GONE; return }
        leading.addView(view, FrameLayout.LayoutParams(MATCH, MATCH)); leading.visibility = View.VISIBLE
    }
    fun addAction(view: View) {
        actions.addView(view, LinearLayout.LayoutParams(WRAP, style.dp(48)).apply { leftMargin = style.dp(6) })
    }
    fun setContent(view: View) { body.removeAllViews(); body.addView(view, FrameLayout.LayoutParams(MATCH, MATCH)) }
    fun onDismiss(action: () -> Unit) { dismissActions.add(action) }

    fun show() {
        if (activity.isFinishing || activity.isDestroyed) return
        dialog.window?.let { window ->
            window.setBackgroundDrawable(ColorDrawable(DeckColors.background))
            window.setLayout(MATCH, MATCH)
            window.clearFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN)
            window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            val keyboardState = if (keyboardOnOpen) WindowManager.LayoutParams.SOFT_INPUT_STATE_VISIBLE else WindowManager.LayoutParams.SOFT_INPUT_STATE_HIDDEN
            window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE or keyboardState)
            window.statusBarColor = DeckColors.background
            window.navigationBarColor = DeckColors.background
        }
        dialog.show()
    }

    fun dismiss() {
        try { if (dialog.isShowing) dialog.dismiss() } catch (_: IllegalArgumentException) { /* window already detached */ }
    }

    fun back() { if (onBack?.invoke() != true) dismiss() }

    fun hideKeyboard() {
        val manager = activity.getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager ?: return
        manager.hideSoftInputFromWindow(root.windowToken, 0)
    }
}

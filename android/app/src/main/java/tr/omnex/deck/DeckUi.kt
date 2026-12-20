package tr.omnex.deck

import android.content.Context
import android.graphics.*
import android.graphics.drawable.GradientDrawable
import android.view.View
import android.view.Gravity
import android.widget.LinearLayout
import android.widget.TextView
import android.text.TextUtils

object DeckColors {
    val background = Color.rgb(7, 14, 36)
    val navy = Color.rgb(17, 42, 99)
    val blue = Color.rgb(13, 73, 255)
    val coral = Color.rgb(255, 86, 91)
    val mint = Color.rgb(112, 243, 189)
    val muted = Color.rgb(151, 170, 204)
    fun color(name: String) = when (name) { "blue" -> blue; "coral" -> coral; "mint" -> mint; else -> navy }
}

class DeckIcon(context: Context, var kind: String, private val ink: Int = Color.WHITE) : View(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = ink; strokeWidth = 5f; style = Paint.Style.STROKE; strokeCap = Paint.Cap.ROUND; strokeJoin = Paint.Join.ROUND }
    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val size = minOf(width, height).toFloat()
        canvas.save(); canvas.translate((width - size) / 2, (height - size) / 2); canvas.scale(size / 64f, size / 64f)
        fun line(x: Float, y: Float, xx: Float, yy: Float) = canvas.drawLine(x,y,xx,yy,paint)
        fun path(vararg values: Float) { val p = Path(); p.moveTo(values[0],values[1]); for(i in 2 until values.size step 2) p.lineTo(values[i],values[i+1]); canvas.drawPath(p,paint) }
        paint.style = Paint.Style.STROKE
        when (kind) {
            "globe" -> { canvas.drawCircle(32f,32f,24f,paint); canvas.drawOval(21f,8f,43f,56f,paint); line(9f,24f,55f,24f); line(9f,40f,55f,40f) }
            "code" -> { path(20f,17f,6f,32f,20f,47f); path(44f,17f,58f,32f,44f,47f); line(38f,10f,26f,54f) }
            "music" -> { path(24f,45f,24f,17f,49f,10f,49f,39f); line(24f,24f,49f,17f); paint.style=Paint.Style.FILL; canvas.drawOval(10f,41f,24f,53f,paint); canvas.drawOval(35f,35f,49f,47f,paint) }
            "capture" -> { path(23f,10f,10f,10f,10f,23f); path(41f,10f,54f,10f,54f,23f); path(10f,41f,10f,54f,23f,54f); path(41f,54f,54f,54f,54f,41f) }
            "play" -> { val p=Path(); p.moveTo(12f,15f); p.lineTo(34f,32f); p.lineTo(12f,49f); p.close(); paint.style=Paint.Style.FILL; canvas.drawPath(p,paint); canvas.drawRoundRect(41f,15f,46f,49f,2f,2f,paint); canvas.drawRoundRect(53f,15f,58f,49f,2f,2f,paint) }
            "mute", "minus", "plus" -> {
                val speaker=Path().apply { moveTo(6f,24f); lineTo(18f,24f); lineTo(33f,12f); lineTo(33f,52f); lineTo(18f,40f); lineTo(6f,40f); close() }
                paint.style=Paint.Style.FILL; canvas.drawPath(speaker,paint); paint.style=Paint.Style.STROKE
                if(kind=="mute") { line(44f,24f,57f,40f); line(57f,24f,44f,40f) } else { line(43f,32f,59f,32f); if(kind=="plus") line(51f,24f,51f,40f) }
            }
            "cpu" -> { canvas.drawRoundRect(15f,15f,49f,49f,3f,3f,paint); for(v in listOf(22f,32f,42f)) { line(v,7f,v,15f); line(v,49f,v,57f); line(7f,v,15f,v); line(49f,v,57f,v) } }
            "gpu" -> { canvas.drawRoundRect(7f,14f,57f,48f,3f,3f,paint); canvas.drawCircle(23f,31f,9f,paint); canvas.drawCircle(44f,31f,9f,paint); line(13f,49f,13f,56f) }
            "ram" -> { canvas.drawRoundRect(5f,17f,59f,45f,3f,3f,paint); for(v in listOf(15f,29f,43f)) canvas.drawRect(v,23f,v+6f,37f,paint); for(v in 12..52 step 8) line(v.toFloat(),46f,v.toFloat(),52f) }
            "broom" -> {
                line(46f,6f,29f,32f)
                val head=Path().apply { moveTo(18f,29f); lineTo(38f,40f); lineTo(29f,57f); quadTo(13f,54f,5f,44f); close() }
                paint.style=Paint.Style.FILL; canvas.drawPath(head,paint)
                paint.color=DeckColors.background; paint.style=Paint.Style.STROKE; paint.strokeWidth=2.5f
                line(17f,39f,12f,47f); line(24f,43f,19f,52f); line(31f,46f,26f,55f)
                paint.color=ink; paint.strokeWidth=5f
            }
            "edit" -> { path(10f,43f,42f,11f,53f,22f,21f,54f,9f,55f,10f,43f); line(35f,18f,46f,29f) }
            else -> { canvas.drawRoundRect(9f,10f,55f,45f,4f,4f,paint); line(32f,46f,32f,55f); line(21f,55f,43f,55f) }
        }
        canvas.restore()
    }
}

/** Proportional native drawing keeps the deck's geometry stable on the small landscape display. */
class DeckTile(context: Context, private val slot: DeckSlot, title: String, val large: Boolean = false, private val compact: Boolean = false) : View(context) {
    var titleText: String = title
        set(value) { if(field != value) { field=value; invalidate() } }
    var needsConfiguration: Boolean = false
        set(value) { if(field != value) { field=value; invalidate() } }
    private val paint=Paint(Paint.ANTI_ALIAS_FLAG)
    private val icon=DeckIcon(context,slot.icon,if(slot.palette=="mint") DeckColors.background else Color.WHITE)
    private val clip=Path()
    private val density=resources.displayMetrics.density
    init { minimumHeight=(48*density).toInt(); isFocusable=true; isClickable=true; contentDescription=title }
    override fun drawableStateChanged() { super.drawableStateChanged(); invalidate() }
    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w=width.toFloat(); val h=height.toFloat(); val ink=if(slot.palette=="mint") DeckColors.background else Color.WHITE
        val base=DeckColors.color(slot.palette)
        val end=when(slot.palette) { "navy" -> Color.rgb(12,35,88); "coral" -> Color.rgb(255,79,86); "mint" -> Color.rgb(107,243,186); else -> Color.rgb(0,64,246) }
        // The translucent configure badge must not dim the background on the next frame.
        paint.alpha=255; paint.shader=LinearGradient(0f,0f,w,h,base,end,Shader.TileMode.CLAMP); paint.style=Paint.Style.FILL
        val radius=13f*density
        clip.reset(); clip.addRoundRect(0f,0f,w,h,radius,radius,Path.Direction.CW)
        canvas.save(); canvas.clipPath(clip); canvas.drawRect(0f,0f,w,h,paint); paint.shader=null
        if(large) {
            paint.color=Color.argb(100,101,170,255); paint.style=Paint.Style.STROKE; paint.strokeWidth=w*.045f
            val arcX=w*1.16f; val arcY=h*.68f
            for(r in listOf(w*.36f,w*.255f)) canvas.drawCircle(arcX,arcY,r,paint)
            paint.style=Paint.Style.FILL; paint.color=Color.rgb(8,26,86)
            val diameter=minOf(w*.31f,h*.69f); val cx=w*.21f; val cy=h*.52f
            canvas.drawCircle(cx,cy,diameter/2,paint)
            drawIcon(canvas,cx-diameter*.36f,cy-diameter*.36f,diameter*.72f)
            val lines=if(titleText=="Oynat / Duraklat") listOf("Oynat /","Duraklat") else wrap(titleText,w*.49f,24f*density)
            text(canvas,lines,w*.44f,h*.5f,24f*density,ink,Paint.Align.LEFT)
        } else {
            var font=if(compact) 18f*density else 17.5f*density
            var lines=if(titleText=="Ekran görüntüsü") listOf("Ekran","görüntüsü") else wrap(titleText,w*.88f,font)
            val wrapped=compact && lines.size>1
            if(wrapped) { font=minOf(15f*density,h*.20f); lines=wrap(titleText,w*.88f,font) }
            val iconSize=if(wrapped) minOf(w*.36f,h*.37f) else if(compact) minOf(w*.52f,h*.60f) else minOf(w*.64f,h*.64f)
            val centerY=if(wrapped) h*.28f else if(compact) h*.33f else h*.37f
            drawIcon(canvas,(w-iconSize)/2,centerY-iconSize/2,iconSize)
            text(canvas,lines,w*.5f,if(wrapped) h*.76f else if(compact) h*.78f else h*.79f,font,ink,Paint.Align.CENTER)
        }
        if(needsConfiguration) {
            paint.style=Paint.Style.STROKE; paint.strokeWidth=density; paint.color=Color.argb(125,255,255,255)
            val x=w-9*density; val y=9*density; canvas.drawCircle(x,y,3.8f*density,paint)
            canvas.drawLine(x-1.7f*density,y,x+1.7f*density,y,paint); canvas.drawLine(x,y-1.7f*density,x,y+1.7f*density,paint)
        }
        if(isPressed) { paint.style=Paint.Style.FILL; paint.color=Color.argb(40,255,255,255); canvas.drawRect(0f,0f,w,h,paint) }
        canvas.restore()
    }
    private fun drawIcon(canvas: Canvas,x: Float,y: Float,size: Float) {
        canvas.save(); canvas.translate(x,y); icon.layout(0,0,size.toInt(),size.toInt()); icon.draw(canvas); canvas.restore()
    }
    private fun wrap(value: String,width: Float,font: Float): List<String> {
        paint.typeface=Typeface.DEFAULT_BOLD; paint.textSize=font
        if(paint.measureText(value)<=width) return listOf(value)
        val words=value.split(" "); var first=""; var second=""
        words.forEach { word -> if(second.isEmpty() && paint.measureText(if(first.isEmpty()) word else "$first $word")<=width) first=if(first.isEmpty()) word else "$first $word" else second=if(second.isEmpty()) word else "$second $word" }
        if(first.isEmpty()) { first=value; second="" }
        fun fit(s:String):String { var t=s; while(t.length>1 && paint.measureText(t)>width) t=t.dropLast(1); return if(t!=s) t.dropLast(1)+"…" else t }
        return listOf(fit(first),fit(second)).filter { it.isNotEmpty() }
    }
    private fun text(canvas:Canvas,lines:List<String>,x:Float,centerY:Float,size:Float,ink:Int,align:Paint.Align) {
        paint.style=Paint.Style.FILL; paint.color=ink; paint.textSize=size; paint.typeface=Typeface.DEFAULT_BOLD; paint.textAlign=align
        val lineHeight=size*1.04f
        val baseline=centerY-(paint.ascent()+paint.descent())/2-(lines.size-1)*lineHeight/2
        lines.take(2).forEachIndexed { i,line -> canvas.drawText(line,x,baseline+i*lineHeight,paint) }
    }
}

class DeckLogo(context:Context):View(context) {
    private val paint=Paint(Paint.ANTI_ALIAS_FLAG)
    override fun onDraw(canvas:Canvas) {
        val d=resources.displayMetrics.density; val cy=height/2f
        for(i in 0..1) {
            val x=2*d+i*9*d
            paint.color=if(i==0) Color.rgb(28,109,255) else DeckColors.coral
            val p=Path().apply { moveTo(x,cy+6*d); lineTo(x+8*d,cy-6*d); lineTo(x+15*d,cy-6*d); lineTo(x+7*d,cy+6*d); close() }
            canvas.drawPath(p,paint)
        }
        paint.color=Color.WHITE; paint.textSize=18*d; paint.typeface=Typeface.create("sans-serif-black",Typeface.BOLD)
        canvas.drawText("OMNEX",28*d,cy-(paint.ascent()+paint.descent())/2,paint)
    }
}


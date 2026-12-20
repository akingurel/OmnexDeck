package tr.omnex.deck

import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.graphics.Typeface
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.view.Gravity
import android.view.View
import android.view.WindowManager
import android.widget.*
import org.json.JSONArray
import org.json.JSONObject
import java.util.UUID
import java.util.concurrent.Executors
import java.util.concurrent.ScheduledFuture
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger

/** Raised inside the polling task when the host reports a sample older than the freshness window. */
private class StaleSample : Exception("Sensör verisi güncel değil.")

class MainActivity : Activity() {
    private val background = DeckColors.background
    private val accent = DeckColors.mint
    private val muted = Color.rgb(149, 167, 184)
    private val worker = Executors.newSingleThreadScheduledExecutor()
    private val busy = AtomicBoolean(false)
    private val commandEpoch = AtomicInteger(0)
    private var polling: ScheduledFuture<*>? = null
    @Volatile private var active = false
    /** Set once control has been handed to StudioActivity; this instance then never starts polling. */
    @Volatile private var routed = false
    @Volatile private var screen = 0
    @Volatile private var api: Api? = null
    @Volatile private var connected = false
    /** Every open secondary window; dismissed on screen change and destroy so none outlives its screen. */
    private val openSheets = mutableListOf<DeckSheet>()
    /** Open windows showing telemetry/connection state; refreshed on every state change (replaces detailText/detailContent). */
    private val liveSheets = mutableListOf<LiveSheet>()
    private var linkIssue = LinkIssue.WAITING
    private var linkReason = "Bağlantı bekleniyor…"
    private var lastFailure: CommandFailure? = null
    private var deferredCommand: (() -> Unit)? = null
    private lateinit var ramCleanControl: View
    private var sampledAtElapsed = 0L
    private val cleanupWait = CleanupWait()
    private var previousWaitSeconds = 0
    private val uiHandler = Handler(Looper.getMainLooper())
    private val freshnessCheck = object : Runnable {
        override fun run() {
            if(!active) return
            if(connected && SystemClock.elapsedRealtime()-sampledAtElapsed>10000) unavailable("Sensör verisi güncel değil; yenilenmesi bekleniyor.", LinkIssue.STALE)
            val remaining = cleanupWait.secondsRemaining(SystemClock.elapsedRealtime())
            if (remaining != previousWaitSeconds) { previousWaitSeconds = remaining; updateControls() }
            uiHandler.postDelayed(this,1000)
        }
    }
    private lateinit var status: TextView
    private lateinit var feedback: TextView
    private lateinit var deckBody: LinearLayout
    private lateinit var profileButton: TextView
    private val deckPreferences by lazy { DeckPreferences(getSharedPreferences("deck_profiles", MODE_PRIVATE)) }
    private val actionLabels = mutableMapOf<String, String>()
    private var latest: JSONObject? = null
    private var feedbackUntil = 0L
    private lateinit var cpu: TextView
    private lateinit var ram: TextView
    private lateinit var gpu: TextView
    private val controls = mutableListOf<Pair<DeckTile, Int>>()
    private val allowed = mutableSetOf<String>()
    private val preferences by lazy { getSharedPreferences("connection", MODE_PRIVATE) }

    private val editorHost = object : KeyEditorHost {
        override val activity: Activity get() = this@MainActivity
        override fun slots(): List<DeckSlot> = deckPreferences.selected.slots
        override fun profileId(): String = deckPreferences.selectedId
        override fun profileName(): String = deckPreferences.selected.name
        override fun title(slot: DeckSlot): String = this@MainActivity.title(slot)
        override fun actionChoices(): List<ActionChoice> = this@MainActivity.actionChoices()
        override fun save(profileId: String, position: Int, slot: DeckSlot): Boolean {
            if (deckPreferences.selectedId != profileId) return false
            deckPreferences.editSlot(position, slot); rebuildTiles(); return true
        }
        override fun present(sheet: DeckSheet, live: LiveSheet?) = this@MainActivity.present(sheet, live)
    }

    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        window.addFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN)
        window.statusBarColor = background
        window.navigationBarColor = background
        val address = preferences.getString("address", "") ?: ""
        val pin = preferences.getString("pin", "") ?: ""
        val token = preferences.getString("token", "") ?: ""
        api = try { if (token.isNotEmpty()) Api(address, pin, token) else null } catch (_: Exception) { null }
        val repair = intent?.getBooleanExtra(EXTRA_REPAIR, false) == true
        // Valid saved pairing: Studio is the deck. Repair keeps the stored pairing until a new one succeeds.
        if (api != null && !repair) { openStudio(afterPairing = false); return }
        if (repair) api = null
        setup()
    }

    /** Hands over to StudioActivity and finishes so this activity never polls in the background. */
    private fun openStudio(afterPairing: Boolean) {
        routed = true; active = false; screen++; commandEpoch.incrementAndGet(); polling?.cancel(false); polling = null
        closeSheets()
        val intent = Intent(this, StudioActivity::class.java)
        // After a new pairing, any older Studio instance (opened before the repair) is replaced so it rereads credentials.
        if (afterPairing) intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TASK)
        startActivity(intent)
        finish()
    }

    override fun onResume() {
        super.onResume()
        if (routed) return
        active = true; startPolling(); uiHandler.post(freshnessCheck)
        val pending = deferredCommand; deferredCommand = null; pending?.invoke()
    }
    override fun onPause() { active = false; uiHandler.removeCallbacks(freshnessCheck); commandEpoch.incrementAndGet(); polling?.cancel(false); polling = null; connected = false; if (!routed && api != null && ::cpu.isInitialized) unavailable("Bağlantı bekleniyor…", LinkIssue.WAITING); super.onPause() }
    override fun onDestroy() { uiHandler.removeCallbacks(freshnessCheck); closeSheets(); worker.shutdownNow(); super.onDestroy() }

    companion object {
        /** Intent extra: open the pairing screen without erasing the stored pairing (set by StudioActivity). */
        const val EXTRA_REPAIR = "repair"
    }

    @Suppress("DEPRECATION")
    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or View.SYSTEM_UI_FLAG_FULLSCREEN or View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
    }

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).toInt()
    private fun label(text: String, size: Float = 14f, color: Int = Color.WHITE): TextView = TextView(this).apply {
        this.text = text; textSize = size; setTextColor(color); setPadding(dp(5), dp(3), dp(5), dp(3))
    }
    private fun root(): LinearLayout = LinearLayout(this).apply {
        orientation = LinearLayout.VERTICAL; setBackgroundColor(this@MainActivity.background); setPadding(dp(4), dp(0), dp(4), dp(0))
        fitsSystemWindows = true
    }

    // --- Secondary window lifecycle -------------------------------------------------------------

    private fun present(sheet: DeckSheet, live: LiveSheet? = null) {
        if (isFinishing || isDestroyed) return
        openSheets.add(sheet); if (live != null) liveSheets.add(live)
        sheet.onDismiss { openSheets.remove(sheet); if (live != null) liveSheets.remove(live) }
        sheet.show()
        live?.refresh(telemetryState())
    }
    private fun closeSheets() {
        // Dismiss listeners run asynchronously, so the registries are cleared here as well.
        val sheets = openSheets.toList(); openSheets.clear(); liveSheets.clear()
        sheets.forEach { it.dismiss() }
    }
    private fun telemetryState() = TelemetryState(connected, latest, sampledAtElapsed, linkIssue, linkReason, busy.get(), "memoryClean" in allowed, active, cleanupWait.secondsRemaining(SystemClock.elapsedRealtime()))
    private fun refreshLive() {
        if (liveSheets.isEmpty()) return
        val state = telemetryState()
        liveSheets.toList().forEach { it.refresh(state) }
    }

    // --- Pairing --------------------------------------------------------------------------------

    private fun setup() {
        deferredCommand = null
        screen++; commandEpoch.incrementAndGet(); polling?.cancel(false); polling = null; connected = false
        closeSheets()
        val style = DeckStyle(this)
        val layout = root().apply { setPadding(dp(16), dp(4), dp(16), dp(12)) }
        val scroll = ScrollView(this).apply { setBackgroundColor(this@MainActivity.background); addView(layout) }; setContentView(scroll)
        val top = LinearLayout(this).apply { gravity = Gravity.CENTER_VERTICAL }
        top.addView(DeckLogo(this), LinearLayout.LayoutParams(dp(112), dp(48)))
        top.addView(style.text("Telefonu eşleştir", 18f, Color.WHITE, bold = true, maxLines = 1), LinearLayout.LayoutParams(0, -2, 1f))
        top.addView(style.badge("USB · TLS", DeckColors.navy, accent))
        layout.addView(top)
        val columns = LinearLayout(this).apply { gravity = Gravity.TOP }
        val steps = style.card()
        steps.addView(style.para("1  Bilgisayarda OmnexDeck.exe'yi aç ve Bağlantı › Kodu aç'a bas."))
        steps.addView(style.para("USB bağlantısı · Bilgisayarda USB bağla düğmesine bas.", 14f, accent))
        steps.addView(style.para("2  Kodu gir; sonra bilgisayarın sertifika kimliğini Windows'takiyle karşılaştır."))
        steps.addView(style.note("Venus E3 · Şifreli USB bağlantısı · Root gerekmez"))
        columns.addView(steps, LinearLayout.LayoutParams(0, -2, 1f).apply { setMargins(0, dp(4), dp(10), 0) })
        val form = style.vertical()
        form.addView(style.text("Eşleştirme kodu", 13f, DeckColors.muted, bold = true))
        val code = EditText(this).apply {
            setSingleLine(); hint = "6 haneli eşleştirme kodu"; setTextColor(Color.WHITE); setHintTextColor(muted)
            inputType = android.text.InputType.TYPE_CLASS_NUMBER; filters = arrayOf(android.text.InputFilter.LengthFilter(6))
            textSize = 20f; background = style.surface(DeckColors.navy, 12, DeckColors.blue); setPadding(dp(14), 0, dp(14), 0); minimumHeight = dp(52)
        }
        form.addView(code, LinearLayout.LayoutParams(-1, -2).apply { topMargin = dp(4) })
        val message = style.para("Sonraki adımda bilgisayarın kimliğini karşılaştıracağız.", 13f, DeckColors.muted)
        form.addView(message)
        lateinit var connect: DeckButton
        connect = style.button("Bilgisayarı doğrula ve eşleştir", Tone.PRIMARY) {
            val entered = "127.0.0.1:47831"
            val enteredCode = code.text.toString()
            if (!enteredCode.matches(Regex("[0-9]{6}"))) { message.text = "6 haneli kodu gir."; return@button }
            val candidate = try { Api(entered) } catch (ex: Exception) { message.text = ex.message; return@button }
            connect.isEnabled = false; message.text = "Bilgisayar kimliği alınıyor…"
            val current = screen
            worker.execute {
                try {
                    val fingerprint = candidate.fingerprint()
                    runOnUiThread {
                        if (isDestroyed || screen != current) return@runOnUiThread
                        connect.isEnabled = true
                        // Trust is granted only by the explicit "Aynı · Eşleştir" action in this sheet.
                        present(fingerprintSheet(this, fingerprint) {
                            if (isDestroyed || screen != current) return@fingerprintSheet
                            connect.isEnabled = false; message.text = "Eşleştiriliyor…"
                            worker.execute {
                                try {
                                    val result = JSONObject(Api(entered, fingerprint).request("/v1/pair", JSONObject().put("code", enteredCode)))
                                    val token = result.getString("token")
                                    runOnUiThread {
                                        if (isDestroyed || screen != current) return@runOnUiThread
                                        // commit(): the new pairing must be on disk before Studio reads it.
                                        preferences.edit().putString("address", entered).putString("pin", fingerprint).putString("token", token).commit()
                                        openStudio(afterPairing = true)
                                    }
                                } catch (ex: Exception) { runOnUiThread { if (!isDestroyed && screen == current) { connect.isEnabled = true; message.text = readable(ex) } } }
                            }
                        })
                    }
                } catch (ex: Exception) { runOnUiThread { if (!isDestroyed && screen == current) { connect.isEnabled = true; message.text = readable(ex) } } }
            }
        }
        form.addView(connect, LinearLayout.LayoutParams(-1, dp(48)).apply { topMargin = dp(6) })
        columns.addView(form, LinearLayout.LayoutParams(0, -2, 1f).apply { topMargin = dp(4) })
        layout.addView(columns)
    }

    // --- Main deck (geometry unchanged) ---------------------------------------------------------

    private fun dashboard() {
        deferredCommand = null
        screen++; controls.clear(); allowed.clear(); connected = false
        closeSheets()
        val layout = root(); setContentView(layout)
        val rail = LinearLayout(this).apply { gravity = Gravity.CENTER_VERTICAL }
        rail.addView(DeckLogo(this), LinearLayout.LayoutParams(dp(112), dp(48)))
        fun divider() { rail.addView(View(this).apply { setBackgroundColor(Color.rgb(117,127,152)) },LinearLayout.LayoutParams(dp(1),dp(20)).apply { setMargins(dp(4),0,dp(4),0) }) }
        divider()
        fun meter(icon: String, title: String, action: () -> Unit): TextView {
            val cell = LinearLayout(this).apply { gravity=Gravity.CENTER_VERTICAL; minimumHeight=dp(48); isFocusable=true; setOnClickListener { action() } }
            cell.addView(DeckIcon(this, icon), LinearLayout.LayoutParams(dp(22),dp(22)))
            val text = label(title, 10f).apply { setSingleLine(); setPadding(dp(3),0,0,0); ellipsize=android.text.TextUtils.TruncateAt.END; typeface=Typeface.DEFAULT_BOLD; setTextSize(android.util.TypedValue.COMPLEX_UNIT_DIP,10f) }
            cell.addView(text,LinearLayout.LayoutParams(0,-2,1f)); rail.addView(cell,LinearLayout.LayoutParams(0,dp(48),if(icon=="ram") .82f else 1.15f)); divider(); return text
        }
        cpu=meter("cpu", "CPU —") { showSensors(0) }; gpu=meter("gpu", "GPU —") { showSensors(1) }; ram=meter("ram", "RAM —") { showMemory() }
        ramCleanControl=LinearLayout(this).apply {
            gravity=Gravity.CENTER; isFocusable=true; contentDescription="RAM'i temizle"
            addView(DeckIcon(this@MainActivity,"broom"),LinearLayout.LayoutParams(dp(28),dp(28)))
            setOnClickListener { command("memoryClean") }
        }
        rail.addView(ramCleanControl,LinearLayout.LayoutParams(dp(48),dp(48))); divider()
        status=label("● USB",12f,muted).apply { gravity=Gravity.CENTER; setSingleLine(); setTextSize(android.util.TypedValue.COMPLEX_UNIT_DIP,12f); minimumHeight=dp(48); isFocusable=true; setOnClickListener { connectionMenu() } }
        rail.addView(status,LinearLayout.LayoutParams(dp(56),dp(48))); layout.addView(rail)
        deckBody=LinearLayout(this)
        layout.addView(deckBody,LinearLayout.LayoutParams(-1,0,1f)); rebuildTiles()
        val footer=LinearLayout(this).apply { gravity=Gravity.CENTER_VERTICAL }
        footer.setPadding(dp(5),0,dp(5),0)
        val profileControl=LinearLayout(this).apply { gravity=Gravity.CENTER_VERTICAL; setOnClickListener { chooseProfile() }; contentDescription="Profil seç"; isFocusable=true }
        profileControl.addView(DeckIcon(this,"app"),LinearLayout.LayoutParams(dp(25),dp(25)))
        profileButton=label("${deckPreferences.selected.name} ⌄",16f).apply { setSingleLine(); setTextSize(android.util.TypedValue.COMPLEX_UNIT_DIP,16f); typeface=Typeface.DEFAULT_BOLD; ellipsize=android.text.TextUtils.TruncateAt.END }
        profileControl.addView(profileButton,LinearLayout.LayoutParams(0,-2,1f)); footer.addView(profileControl,LinearLayout.LayoutParams(dp(180),dp(48)))
        // Compact status text; tapping it opens the connection window with the full reason.
        feedback=label("1 / 1",16f).apply { gravity=Gravity.CENTER; maxLines=2; setTextSize(android.util.TypedValue.COMPLEX_UNIT_DIP,16f); typeface=Typeface.DEFAULT_BOLD; ellipsize=android.text.TextUtils.TruncateAt.END; isFocusable=true; setOnClickListener { connectionMenu() } }
        footer.addView(feedback,LinearLayout.LayoutParams(0,dp(48),1f))
        val editControl=LinearLayout(this).apply { gravity=Gravity.CENTER_VERTICAL or Gravity.RIGHT; setOnClickListener { choosePosition() }; contentDescription="Tuşları düzenle"; isFocusable=true }
        editControl.addView(DeckIcon(this,"edit"),LinearLayout.LayoutParams(dp(25),dp(25)))
        editControl.addView(label("Düzenle",16f).apply { setTextSize(android.util.TypedValue.COMPLEX_UNIT_DIP,16f); typeface=Typeface.DEFAULT_BOLD },LinearLayout.LayoutParams(-2,-2))
        footer.addView(editControl,LinearLayout.LayoutParams(dp(180),dp(48)))
        layout.addView(footer)
    }

    private fun title(slot: DeckSlot): String = slot.label.ifBlank { if(slot.action.startsWith("app") && slot.action !in allowed) presetTitle(slot.action) else actionLabels[slot.action] ?: actionTitle(slot.action) }
    private fun presetTitle(id:String):String = when(id) { "app1" -> "Tarayıcı"; "app2" -> "Kod"; "app3" -> "Müzik"; "app4" -> "Ekran görüntüsü"; else -> actionTitle(id) }
    private fun actionTitle(id: String): String = when(id) {
        "app1" -> "Kısayol 1"; "app2" -> "Kısayol 2"; "app3" -> "Kısayol 3"; "app4" -> "Kısayol 4"
        "playPause" -> "Oynat / Duraklat"; "mute" -> "Sessiz"; "volumeDown" -> "Ses −"; "volumeUp" -> "Ses +"; "memoryClean" -> "RAM'i temizle"; else -> "Atanmadı"
    }
    private fun actionChoices(): List<ActionChoice> = ACTION_IDS.map { id ->
        val state = when {
            id in allowed -> ActionState.READY
            !connected -> ActionState.OFFLINE
            id.startsWith("app") -> ActionState.NOT_ASSIGNED
            else -> ActionState.UNAVAILABLE
        }
        ActionChoice(id, actionLabels[id] ?: actionTitle(id), state)
    }
    private fun rebuildTiles() {
        deckBody.removeAllViews(); controls.clear()
        fun tile(position: Int, large: Boolean = false): DeckTile {
            val slot=deckPreferences.selected.slots[position]
            return DeckTile(this,slot,title(slot),large,position>=5).apply {
                setOnClickListener {
                    val action=deckPreferences.selected.slots[position].action
                    if(action !in allowed) editPosition(position) else command(action)
                }
                setOnLongClickListener { editPosition(position); true }
                controls.add(this to position)
            }
        }
        fun parameters(weight: Float=1f) = LinearLayout.LayoutParams(0,-1,weight).apply { setMargins(dp(4),dp(4),dp(4),dp(4)) }
        val left=LinearLayout(this).apply { orientation=LinearLayout.VERTICAL }
        for(row in 0..1) {
            val line=LinearLayout(this)
            for(col in 0..1) line.addView(tile(row*2+col),parameters())
            left.addView(line,LinearLayout.LayoutParams(-1,0,1f))
        }
        deckBody.addView(left,LinearLayout.LayoutParams(0,-1,0.44f))
        val right=LinearLayout(this).apply { orientation=LinearLayout.VERTICAL }
        right.addView(tile(4,true),LinearLayout.LayoutParams(-1,0,2.1f).apply { setMargins(dp(4),dp(4),dp(4),dp(4)) })
        val audio=LinearLayout(this)
        for(position in 5..7) audio.addView(tile(position),parameters())
        right.addView(audio,LinearLayout.LayoutParams(-1,0,1f))
        deckBody.addView(right,LinearLayout.LayoutParams(0,-1,0.56f)); updateControls()
    }

    // --- Secondary windows ----------------------------------------------------------------------

    private fun connectionMenu() {
        val sheet = ConnectionSheet(this, { present(it) }, { lastFailure }) { api = null; setup() }
        present(sheet.sheet, sheet)
    }
    private fun showSensors(tab: Int) { val sheet = SensorSheet(this, tab); present(sheet.sheet, sheet) }
    private fun showMemory() { val sheet = MemorySheet(this) { command("memoryClean") }; present(sheet.sheet, sheet) }
    private fun showMemoryOutcome(outcome: MemoryOutcome) { present(memoryResultSheet(this, outcome)) }
    private fun chooseProfile() { present(ProfileSheet(this, deckPreferences, { present(it) }) { refreshProfile() }.sheet) }
    private fun refreshProfile() { profileButton.text="${deckPreferences.selected.name} ⌄"; rebuildTiles() }
    private fun choosePosition() { showKeyChooser(editorHost) }
    private fun editPosition(position: Int) { KeyEditor(editorHost, position).open() }

    // --- Polling and commands (busy / replay / screen / epoch protections unchanged) -------------

    private fun startPolling() {
        if (!active || api == null || polling != null) return
        val current = screen; val client = api ?: return
        polling = worker.scheduleWithFixedDelay({
            if (!active) return@scheduleWithFixedDelay
            try {
                val snapshot = JSONObject(client.request("/v1/status"))
                val age=snapshot.optDouble("sampleAgeSeconds",Double.MAX_VALUE)
                if (age !in 0.0..10.0) throw StaleSample()
                val sampleTime=SystemClock.elapsedRealtime()-(age*1000).toLong()
                val buttons = JSONArray(client.request("/v1/actions"))
                runOnUiThread { if (active && screen == current) {
                    if(SystemClock.elapsedRealtime()-sampleTime<=10000) render(snapshot, buttons, sampleTime)
                    else unavailable("Sensör verisi güncel değil.", LinkIssue.STALE)
                } }
            } catch (ex: Exception) { runOnUiThread { if (active && screen == current) unavailable(readable(ex), classify(ex)) } }
        }, 0, 2, TimeUnit.SECONDS)
    }

    private fun render(data: JSONObject, actions: JSONArray, sampleTime: Long) {
        connected = true; latest=data; sampledAtElapsed=sampleTime
        linkIssue = LinkIssue.NONE; linkReason = "Şifreli USB bağlantısı etkin."
        val all = SensorMath.sensors(data)
        cpu.text = "CPU ${format(SensorMath.cpuLoad(data))}% ${format(SensorMath.primaryTemperature(all, "Cpu"))}°"
        ram.text = "RAM ${format(SensorMath.memoryLoad(data))}%"
        gpu.text = "GPU ${format(SensorMath.gpuLoad(all))}% ${format(SensorMath.primaryTemperature(all, "Gpu"))}°"
        status.text = "● USB"; status.setTextColor(accent); status.contentDescription="USB bağlı · ${data.optString("computer")}"
        allowed.clear(); actionLabels.clear()
        for (i in 0 until actions.length()) {
            val action = actions.getJSONObject(i); val id = action.getString("id")
            if(id in ACTION_IDS) { if(action.optBoolean("enabled")) allowed.add(id); actionLabels[id]=action.optString("label",actionTitle(id)) }
        }
        if(System.currentTimeMillis()>feedbackUntil) showFeedback("1 / 1", "Hazır · bağlantı ayrıntısı için dokun", 0)
        updateControls()
    }

    private fun command(id: String) {
        val client = api ?: return
        if (id == "memoryClean" && cleanupWait.secondsRemaining(SystemClock.elapsedRealtime()) > 0) return
        if (!active || !connected || id !in ACTION_IDS || id !in allowed || !busy.compareAndSet(false, true)) return
        showFeedback(if(id=="memoryClean") "RAM temizleniyor…" else "Gönderiliyor…", null, if(id=="memoryClean") 60000L else 4000L)
        updateControls(); val current = screen; val epoch=commandEpoch.get()
        worker.execute {
            var failure: Exception? = null
            var sent=false
            var response: String? = null
            try {
                // Polling shares this worker: do not send a queued action after pause or re-pair.
                if(active && connected && screen==current && api===client && commandEpoch.get()==epoch) {
                    response=client.request("/v1/actions/$id", JSONObject(), UUID.randomUUID().toString()); sent=true
                }
            } catch (ex: Exception) { failure = ex }
            busy.set(false)
            runOnUiThread {
                if (!isDestroyed && screen == current) {
                    // Keep an in-flight result when the phone temporarily leaves the foreground.
                    if (id == "memoryClean" && (sent || failure is ApiError && (failure as ApiError).status in listOf(429, 500))) cleanupWait.completed(SystemClock.elapsedRealtime())
                    if (active) finishCommand(id, sent, response, failure)
                    else { feedbackUntil = 0; deferredCommand = { finishCommand(id, sent, response, failure) } }
                }
            }
        }
    }

    private fun finishCommand(id: String, sent: Boolean, response: String?, failure: Exception?) {
        if (failure != null) {
            val reason = readable(failure)
            lastFailure = CommandFailure(actionLabels[id] ?: actionTitle(id), reason, System.currentTimeMillis())
            showFeedback(brief(failure), "$reason · ayrıntı için dokun", 5000)
            val connectionFailed = failure !is ApiError || failure.status==401 || failure.status==403
            if (connectionFailed) unavailable(reason, classify(failure)) else updateControls()
            if (id=="memoryClean") showMemoryOutcome(MemoryOutcome.failed(reason, failure is ApiError && failure.status==429, failure !is ApiError))
            return
        }
        if (id=="memoryClean" && sent) {
            // A missing or malformed measurement is reported as incomplete, never as success.
            val outcome = MemoryOutcome.parse(response)
            showFeedback(if (outcome.complete) "✓ Temizleme bitti" else "Sonuç eksik", null, 4000)
            updateControls(); showMemoryOutcome(outcome)
        } else {
            showFeedback(if(sent) "✓ Komut gönderildi" else "Komut iptal edildi", null, 4000)
            updateControls()
        }
    }

    private fun showFeedback(text: String, description: String?, durationMs: Long) {
        feedback.text = text; feedback.contentDescription = description ?: text
        if (durationMs > 0) feedbackUntil = System.currentTimeMillis() + durationMs
    }

    private fun unavailable(reason: String, issue: LinkIssue = LinkIssue.OTHER) {
        connected=false; latest=null; allowed.clear(); linkIssue=issue; linkReason=reason
        cpu.text="CPU —"; ram.text="RAM —"; gpu.text="GPU —"
        status.text="● USB"; status.setTextColor(DeckColors.coral); status.contentDescription=reason
        if(System.currentTimeMillis()>feedbackUntil) showFeedback(issue.brief, "$reason · ayrıntı için dokun", 0)
        updateControls()
    }
    private fun updateControls() {
        val canClean=active && connected && !busy.get() && "memoryClean" in allowed && cleanupWait.secondsRemaining(SystemClock.elapsedRealtime()) == 0
        if(::ramCleanControl.isInitialized) { ramCleanControl.isEnabled=canClean; ramCleanControl.alpha=if(canClean) 1f else .4f }
        controls.forEach { (view,position) ->
            val slot=deckPreferences.selected.slots[position]
            view.titleText=title(slot)
            view.isEnabled=!busy.get() && (connected || slot.action.startsWith("app") || slot.action.isBlank())
            view.alpha=1f
            view.needsConfiguration=slot.action !in allowed && (slot.action.startsWith("app") || slot.action.isBlank())
            view.contentDescription="${title(slot)} · " + when { slot.action.isEmpty() -> "Atanmadı, düzenlemek için dokunun"; !connected -> "USB bekleniyor"; slot.action !in allowed -> "Windows'ta uygulama seçin; düzenlemek için dokunun"; else -> "Hazır" }
        }
        refreshLive()
    }
    private fun format(value: Double?): String = SensorMath.format(value)
    private fun readable(ex: Exception): String = when (ex) {
        is ApiError -> ex.message ?: "Bağlantı hatası"
        is javax.net.ssl.SSLException -> "Sertifika doğrulanamadı. Bilgisayar kimliğini ve telefon tarihini kontrol et."
        is java.net.SocketTimeoutException -> "Bilgisayar yanıt vermiyor · tekrar deneniyor"
        is java.net.ConnectException -> "USB bağlantısı yok · Bilgisayarda USB bağla'ya bas"
        else -> ex.message ?: "Bağlantı kurulamadı"
    }
    private fun classify(ex: Exception): LinkIssue = when (ex) {
        is StaleSample -> LinkIssue.STALE
        is ApiError -> if (ex.status == 401 || ex.status == 403) LinkIssue.AUTH else LinkIssue.OTHER
        is javax.net.ssl.SSLException -> LinkIssue.CERT
        is java.net.SocketTimeoutException -> LinkIssue.TIMEOUT
        is java.net.ConnectException -> LinkIssue.NO_USB
        else -> LinkIssue.OTHER
    }
    /** Short footer label; the full reason stays available in the connection window. */
    private fun brief(ex: Exception): String = if (ex is ApiError) when (ex.status) {
        401 -> "Eşleştirme geçersiz"; 403 -> "Erişim reddedildi"; 404 -> "EXE atanmamış"; 409 -> "Tekrar reddedildi"; 429 -> "30 sn bekleyin"; else -> "Hata ${ex.status}"
    } else classify(ex).brief
}

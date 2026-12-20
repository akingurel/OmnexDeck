package tr.omnex.deck

import android.content.Context
import android.content.SharedPreferences
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.text.Collator
import java.util.Calendar
import java.util.Locale
import java.util.TimeZone
import java.util.UUID

/** Raised for any host or cache document that does not satisfy the Workspace schema; the caller keeps its cache. */
internal class StudioFormatException(message: String) : Exception(message)

// --- Workspace schema 2 (mirrors src/Omnex.Core/Workspace.cs; the host stays authoritative) --------------------

internal data class StudioAction(
    val kind: String = "none",
    val target: String = "",
    val delayMs: Int = 0,
    val steps: List<StudioAction> = emptyList()
)

internal data class StudioTile(
    val id: String,
    val label: String,
    val icon: String,
    val color: String,
    val column: Int,
    val row: Int,
    val width: Int,
    val height: Int,
    val action: StudioAction
) {
    fun covers(col: Int, r: Int): Boolean = col in column until column + width && r in row until row + height
}

internal data class StudioPage(val id: String, val name: String, val tiles: List<StudioTile>)

internal data class StudioProfile(val id: String, val name: String, val pages: List<StudioPage>)

internal data class StudioWorkspace(val revision: Long, val selectedProfileId: String, val profiles: List<StudioProfile>) {
    /** Host revision 0 with no profiles: the phone's legacy profiles must be imported once. */
    val needsImport: Boolean get() = revision == 0L && profiles.isEmpty()

    fun profile(id: String?): StudioProfile? = profiles.firstOrNull { it.id == id }

    fun locate(tileId: String): Triple<StudioProfile, StudioPage, StudioTile>? {
        for (profile in profiles) for (page in profile.pages) page.tiles.firstOrNull { it.id == tileId }?.let { return Triple(profile, page, it) }
        return null
    }

    fun findPage(pageId: String): Pair<StudioProfile, StudioPage>? {
        for (profile in profiles) profile.pages.firstOrNull { it.id == pageId }?.let { return profile to it }
        return null
    }

    private fun mapPage(pageId: String, transform: (StudioPage) -> StudioPage): StudioWorkspace =
        copy(profiles = profiles.map { profile -> profile.copy(pages = profile.pages.map { if (it.id == pageId) transform(it) else it }) })

    /** Replaces the tile with the same id on [pageId], or adds it when the page does not contain it yet. */
    fun withTile(pageId: String, tile: StudioTile): StudioWorkspace = mapPage(pageId) { page ->
        if (page.tiles.any { it.id == tile.id }) page.copy(tiles = page.tiles.map { if (it.id == tile.id) tile else it })
        else page.copy(tiles = page.tiles + tile)
    }

    fun withoutTile(pageId: String, tileId: String): StudioWorkspace = mapPage(pageId) { page -> page.copy(tiles = page.tiles.filter { it.id != tileId }) }

    fun toJson(): JSONObject = JSONObject()
        .put("schemaVersion", 2)
        .put("revision", revision)
        .put("selectedProfileId", selectedProfileId)
        .put("profiles", JSONArray().apply { profiles.forEach { put(profileJson(it)) } })

    private fun profileJson(profile: StudioProfile) = JSONObject().put("id", profile.id).put("name", profile.name)
        .put("pages", JSONArray().apply { profile.pages.forEach { put(pageJson(it)) } })

    private fun pageJson(page: StudioPage) = JSONObject().put("id", page.id).put("name", page.name)
        .put("tiles", JSONArray().apply { page.tiles.forEach { put(tileJson(it)) } })

    private fun tileJson(tile: StudioTile) = JSONObject().put("id", tile.id).put("label", tile.label).put("icon", tile.icon)
        .put("color", tile.color).put("column", tile.column).put("row", tile.row).put("width", tile.width).put("height", tile.height)
        .put("action", actionJson(tile.action))

    private fun actionJson(action: StudioAction): JSONObject = JSONObject().put("kind", action.kind).put("target", action.target)
        .put("delayMs", action.delayMs).put("steps", JSONArray().apply { action.steps.forEach { put(actionJson(it)) } })

    companion object {
        fun newId(): String = UUID.randomUUID().toString().replace("-", "")
    }
}

internal object StudioRules {
    const val COLUMNS = 6
    const val ROWS = 3
    const val MAX_PROFILES = 20
    const val MAX_PAGES = 12
    const val MAX_TILES = 18
    const val NAME_MAX = 24
    const val LABEL_MAX = 32
    const val TARGET_MAX = 2048
    val COLORS = listOf("navy", "blue", "coral", "mint", "purple", "amber")
    val ICONS = listOf("auto", "app", "globe", "code", "music", "capture", "play", "mute", "minus", "plus", "ram", "folder", "keyboard", "sequence", "mic", "next", "previous")
    val MEDIA = listOf("playPause", "next", "previous", "mute", "volumeDown", "volumeUp", "microphone")
    private val MODIFIERS = setOf("CTRL", "ALT", "SHIFT", "WIN")
    private val NAMED = setOf("CTRL", "ALT", "SHIFT", "WIN", "ENTER", "TAB", "ESC", "SPACE", "BACKSPACE", "DELETE", "INSERT", "HOME", "END",
        "PAGEUP", "PAGEDOWN", "LEFT", "UP", "RIGHT", "DOWN", "PRINTSCREEN")
    private val DRIVE_PATH = Regex("""^[A-Za-z]:[\\/].*""")
    private val UNC_PATH = Regex("""^\\\\[^\\/]+[\\/][^\\/]+.*""")

    fun isId(value: String?): Boolean = value != null && value.length in 1..128 &&
        value.all { it in 'a'..'z' || it in 'A'..'Z' || it in '0'..'9' || it == '_' || it == '-' || it == '.' }

    fun hasControl(value: String): Boolean = value.any { Character.isISOControl(it) }

    fun textError(value: String?, max: Int, title: String): String? =
        if (value == null || value.isBlank() || value.length > max || hasControl(value)) "$title 1–$max karakter olmalı." else null

    fun validIcon(icon: String): Boolean = icon in ICONS || (icon.startsWith("asset:") && isId(icon.substring(6)))

    fun windowsPath(value: String): Boolean = DRIVE_PATH.matches(value) || UNC_PATH.matches(value)

    fun urlValid(value: String): Boolean = try {
        val uri = java.net.URI(value.trim())
        val scheme = uri.scheme?.lowercase(Locale.ROOT)
        (scheme == "http" || scheme == "https") && !uri.host.isNullOrBlank() && uri.rawUserInfo == null
    } catch (_: Exception) { false }

    /** Port of KeyGesture.Parse; returns a Turkish error or null. Uses Locale.ROOT so "win" never becomes "WİN". */
    fun hotkeyError(input: String): String? {
        val parts = input.split('+').map { it.trim() }
        if (parts.size !in 1..5 || parts.map { it.uppercase(Locale.ROOT) }.toSet().size != parts.size) return "Geçersiz klavye kısayolu."
        parts.forEachIndexed { index, part ->
            val key = part.uppercase(Locale.ROOT)
            val modifier = key in MODIFIERS
            if ((index < parts.size - 1) != modifier) return "Kısayol değiştiricilerden ve tek bir tuştan oluşmalı (Ctrl+Shift+S)."
            val supported = key in NAMED || (key.length == 1 && (key[0] in 'A'..'Z' || key[0] in '0'..'9')) ||
                (key.length in 2..3 && key[0] == 'F' && key.substring(1).toIntOrNull() in 1..24)
            if (!supported) return "Desteklenmeyen kısayol tuşu."
        }
        return null
    }

    /**
     * Mirrors WorkspaceRules.ValidateAction. Host documents are checked structurally ([strict] = false) so a
     * host-side parser difference never rejects a valid workspace; phone drafts are checked strictly.
     */
    fun actionError(action: StudioAction, strict: Boolean, inSequence: Boolean = false): String? {
        if (action.target.length > TARGET_MAX || hasControl(action.target)) return "Geçersiz eylem verisi."
        if (action.kind != "sequence" && action.steps.isNotEmpty()) return "Yalnız çoklu eylem adımlar içerebilir."
        return when (action.kind) {
            "none" -> if (inSequence) "Çoklu eylemde boş adım olamaz." else null
            "screenshot" -> null
            "app" -> if (isId(action.target)) null else "Listeden bir uygulama seçin."
            "legacyApp" -> if (!strict || (windowsPath(action.target) && action.target.endsWith(".exe", true))) null else "Geçersiz eski uygulama ataması."
            "folder" -> if (!strict || windowsPath(action.target)) null else "Klasörün tam yolunu yazın (ör. C:\\Users\\Ad\\Belgeler)."
            "url" -> if (!strict || urlValid(action.target)) null else "Yalnız http:// veya https:// ile başlayan bir web adresi kullanılabilir."
            "hotkey" -> if (!strict) null else hotkeyError(action.target)
            "media" -> if (action.target in MEDIA) null else "Geçersiz medya eylemi."
            "memoryClean" -> if (inSequence) "RAM temizliği çoklu eyleme eklenemez." else null
            "delay" -> if (!inSequence || action.delayMs !in 0..5000) "Bekleme yalnız çoklu eylemde, en fazla 5 saniye olabilir." else null
            "sequence" -> {
                if (inSequence || action.steps.size !in 1..12) return "Çoklu eylem 1–12 adımdan oluşmalı, iç içe olmamalı."
                var total = 0
                for (step in action.steps) {
                    actionError(step, strict, true)?.let { return it }
                    if (step.kind == "delay") total += step.delayMs
                }
                if (total > 30000) "Toplam bekleme en fazla 30 saniye olabilir." else null
            }
            else -> "Bu eylem türünü telefon sürümü tanımıyor. Telefon uygulamasını güncelleyin."
        }
    }
}

// --- Defensive JSON parsing ---------------------------------------------------------------------------------

internal object StudioJson {
    private fun fail(message: String): Nothing = throw StudioFormatException(message)

    private fun string(obj: JSONObject, key: String): String = obj.opt(key) as? String ?: fail("Profil verisi eksik: $key")

    private fun integer(obj: JSONObject, key: String, min: Int, max: Int, default: Int? = null): Int {
        val raw = obj.opt(key)
        if (raw == null || raw == JSONObject.NULL) return default ?: fail("Profil verisi eksik: $key")
        val number = raw as? Number ?: fail("Geçersiz sayı: $key")
        val value = number.toDouble()
        if (value.isNaN() || value != Math.floor(value) || value < min || value > max) fail("Geçersiz sayı: $key")
        return value.toInt()
    }

    private fun array(obj: JSONObject, key: String, max: Int): JSONArray {
        val values = obj.opt(key) as? JSONArray ?: fail("Profil verisi eksik: $key")
        if (values.length() > max) fail("Profil sınırları aşıldı.")
        return values
    }

    private fun objectAt(values: JSONArray, index: Int): JSONObject = values.opt(index) as? JSONObject ?: fail("Bozuk profil kaydı.")

    private fun id(value: String, ids: HashSet<String>) { if (!StudioRules.isId(value) || !ids.add(value)) fail("Kimlikler geçerli ve benzersiz olmalı.") }

    private fun text(value: String, max: Int, title: String) { StudioRules.textError(value, max, title)?.let { fail(it) } }

    /** Parses and validates a WorkspaceDocument; accepts `{document:{…}}` wrappers defensively. */
    fun parseWorkspace(input: JSONObject): StudioWorkspace {
        val root = input.opt("document") as? JSONObject ?: input
        val schema = root.opt("schemaVersion") as? Number
        if (schema == null || schema.toDouble() != 2.0) fail("Windows ve telefon profil sürümleri uyuşmuyor. İki uygulamayı da güncelleyin.")
        val revisionValue = root.opt("revision") as? Number ?: fail("Profil sürümü eksik.")
        if (revisionValue !is Int && revisionValue !is Long) fail("Profil sürümü geçersiz.")
        val revision = revisionValue.toLong()
        if (revision < 0) fail("Profil sürümü geçersiz.")
        val selected = root.opt("selectedProfileId") as? String ?: ""
        val list = array(root, "profiles", StudioRules.MAX_PROFILES)
        if (revision == 0L && list.length() == 0) return StudioWorkspace(0, selected, emptyList())
        if (list.length() < 1) fail("1–20 profil olmalı.")
        val ids = HashSet<String>()
        val profiles = (0 until list.length()).map { parseProfile(objectAt(list, it), ids) }
        if (profiles.none { it.id == selected }) fail("Seçili profil bulunamadı.")
        return StudioWorkspace(revision, selected, profiles)
    }

    private fun parseProfile(obj: JSONObject, ids: HashSet<String>): StudioProfile {
        val profileId = string(obj, "id"); id(profileId, ids)
        val name = string(obj, "name"); text(name, StudioRules.NAME_MAX, "Profil adı")
        val pages = array(obj, "pages", StudioRules.MAX_PAGES)
        if (pages.length() < 1) fail("Her profilde 1–12 sayfa olmalı.")
        return StudioProfile(profileId, name, (0 until pages.length()).map { parsePage(objectAt(pages, it), ids) })
    }

    private fun parsePage(obj: JSONObject, ids: HashSet<String>): StudioPage {
        val pageId = string(obj, "id"); id(pageId, ids)
        val name = string(obj, "name"); text(name, StudioRules.NAME_MAX, "Sayfa adı")
        val tiles = array(obj, "tiles", StudioRules.MAX_TILES)
        val cells = Array(StudioRules.COLUMNS) { BooleanArray(StudioRules.ROWS) }
        return StudioPage(pageId, name, (0 until tiles.length()).map { parseTile(objectAt(tiles, it), ids, cells) })
    }

    private fun parseTile(obj: JSONObject, ids: HashSet<String>, cells: Array<BooleanArray>): StudioTile {
        val tileId = string(obj, "id"); id(tileId, ids)
        val label = string(obj, "label"); text(label, StudioRules.LABEL_MAX, "Tuş adı")
        val icon = string(obj, "icon"); if (!StudioRules.validIcon(icon)) fail("Geçersiz simge.")
        val color = string(obj, "color"); if (color !in StudioRules.COLORS) fail("Geçersiz tuş rengi.")
        val column = integer(obj, "column", 0, StudioRules.COLUMNS - 1)
        val row = integer(obj, "row", 0, StudioRules.ROWS - 1)
        val width = integer(obj, "width", 1, StudioRules.COLUMNS)
        val height = integer(obj, "height", 1, StudioRules.ROWS)
        if (column > StudioRules.COLUMNS - width || row > StudioRules.ROWS - height) fail("Tuş sayfa sınırlarının dışında.")
        for (x in column until column + width) for (y in row until row + height) {
            if (cells[x][y]) fail("Tuşlar birbiriyle çakışıyor.")
            cells[x][y] = true
        }
        val action = parseAction(obj.opt("action") as? JSONObject ?: fail("Tuş eylemi eksik."), 0)
        StudioRules.actionError(action, strict = false)?.let { fail(it) }
        return StudioTile(tileId, label, icon, color, column, row, width, height, action)
    }

    private fun parseAction(obj: JSONObject, depth: Int): StudioAction {
        if (depth > 1) fail("Çoklu eylem iç içe olamaz.")
        val kind = string(obj, "kind")
        val target = when (val raw = obj.opt("target")) { null, JSONObject.NULL -> ""; is String -> raw; else -> fail("Geçersiz eylem verisi.") }
        val delay = integer(obj, "delayMs", 0, 60000, default = 0)
        val stepsRaw = when (val raw = obj.opt("steps")) { null, JSONObject.NULL -> JSONArray(); is JSONArray -> raw; else -> fail("Geçersiz eylem adımları.") }
        if (stepsRaw.length() > 12) fail("Çoklu eylem en fazla 12 adım olabilir.")
        val steps = (0 until stepsRaw.length()).map { parseAction(objectAt(stepsRaw, it), depth + 1) }
        return StudioAction(kind, target, delay, steps)
    }

    // --- Status ---

    private fun clean(value: Any?, max: Int = 160): String? =
        (value as? String)?.filter { !Character.isISOControl(it) }?.trim()?.take(max)?.ifBlank { null }

    private fun finite(obj: JSONObject, key: String): Double? = (obj.opt(key) as? Number)?.toDouble()?.takeIf { it.isFinite() }
    private fun percent(obj: JSONObject, key: String): Double? = finite(obj, key)?.takeIf { it in 0.0..100.0 }
    /** Unreadable or non-physical temperatures are null, never 0 °C. */
    private fun temperature(obj: JSONObject, key: String): Double? = finite(obj, key)?.takeIf { it > 0.0 && it < 150.0 }
    private fun bool(obj: JSONObject, key: String): Boolean? = obj.opt(key) as? Boolean

    fun parseStatus(root: JSONObject): StudioStatus {
        val age = finite(root, "sampleAgeSeconds") ?: Double.MAX_VALUE
        val revision = (root.opt("workspaceRevision") as? Number)?.let { if (it is Int || it is Long) it.toLong() else null }?.takeIf { it >= 0 }
        val audio = (root.opt("audio") as? JSONObject)?.let { a ->
            val outputs = (a.opt("outputs") as? JSONArray)?.let { list ->
                (0 until minOf(list.length(), 24)).mapNotNull { i ->
                    val o = list.opt(i) as? JSONObject ?: return@mapNotNull null
                    val id = clean(o.opt("id"), 512) ?: return@mapNotNull null
                    StudioOutput(id, clean(o.opt("name"), 80) ?: "Ses aygıtı", bool(o, "isDefault") == true)
                }.distinctBy { it.id }
            } ?: emptyList()
            StudioAudio(percent(a, "volume"), bool(a, "muted"), bool(a, "microphoneMuted"), outputs, clean(a.opt("error"), 240))
        }
        val media = (root.opt("media") as? JSONObject)?.let { m ->
            StudioMedia(clean(m.opt("title"), 120), clean(m.opt("artist"), 120), clean(m.opt("application"), 80),
                bool(m, "playing") == true, bool(m, "available") == true, clean(m.opt("error"), 240))
        }
        val history = (root.opt("history") as? JSONArray)?.let { list ->
            val start = maxOf(0, list.length() - 180)
            (start until list.length()).mapNotNull { i ->
                val h = list.opt(i) as? JSONObject ?: return@mapNotNull null
                StudioSample(parseTime(h.opt("sampledAt") as? String), percent(h, "cpuLoad"), percent(h, "gpuLoad"), percent(h, "memoryLoad"),
                    temperature(h, "cpuTemp"), temperature(h, "gpuTemp"))
            }
        } ?: emptyList()
        return StudioStatus(root, clean(root.opt("computer"), 64) ?: "", age, parseTime(root.opt("sampledAt") as? String), revision,
            audio, media, history, bool(root, "sensorElevated"), clean(root.opt("warning"), 240), autoPages(root), root.opt("spotify") == true,
            root.opt("spotifyScopes") == true, root.opt("spotifyRunning") == true)
    }

    private fun autoPages(root: JSONObject): List<String> {
        val list = root.opt("autoPages") as? JSONArray ?: return emptyList()
        return (0 until minOf(list.length(), StudioRules.MAX_PROFILES)).mapNotNull { i ->
            (list.opt(i) as? String)?.takeIf { it.length in 1..128 && it.all { c -> c.isLetterOrDigit() && c.code < 128 || c in "_-." } }
        }
    }

    fun parseCatalog(root: JSONObject): List<StudioApp> {
        val items = root.opt("items") as? JSONArray ?: fail("Uygulama listesi okunamadı.")
        val seen = HashSet<String>()
        val result = ArrayList<StudioApp>()
        for (i in 0 until minOf(items.length(), 5000)) {
            val item = items.opt(i) as? JSONObject ?: continue
            val id = item.opt("id") as? String ?: continue
            if (!StudioRules.isId(id) || !seen.add(id)) continue
            val name = clean(item.opt("name"), 120) ?: continue
            result.add(StudioApp(id, name, clean(item.opt("kind"), 24) ?: "", (item.opt("panel") as? String)?.takeIf { it in AppPages.KNOWN }))
        }
        val collator = Collator.getInstance(Locale("tr", "TR")).apply { strength = Collator.SECONDARY }
        return result.sortedWith { a, b -> collator.compare(a.name, b.name) }
    }

    private val ISO = Regex("""^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.(\d+))?(Z|[+-]\d{2}:\d{2})?$""")

    /** ISO-8601 (DateTimeOffset) to epoch milliseconds without java.time, which needs API 26. */
    fun parseTime(value: String?): Long? {
        val match = ISO.matchEntire(value ?: return null) ?: return null
        val g = match.groupValues
        return try {
            val calendar = Calendar.getInstance(TimeZone.getTimeZone("UTC"))
            calendar.clear()
            calendar.set(g[1].toInt(), g[2].toInt() - 1, g[3].toInt(), g[4].toInt(), g[5].toInt(), g[6].toInt())
            var millis = calendar.timeInMillis + g[7].take(3).padEnd(3, '0').toInt()
            val zone = g[8]
            if (zone.isNotEmpty() && zone != "Z") {
                val sign = if (zone[0] == '-') -1 else 1
                millis -= sign * (zone.substring(1, 3).toInt() * 60 + zone.substring(4, 6).toInt()) * 60000L
            }
            millis
        } catch (_: Exception) { null }
    }
}

internal class StudioOutput(val id: String, val name: String, val isDefault: Boolean)
internal class StudioAudio(val volume: Double?, val muted: Boolean?, val microphoneMuted: Boolean?, val outputs: List<StudioOutput>, val error: String?)
internal class StudioMedia(val title: String?, val artist: String?, val application: String?, val playing: Boolean, val available: Boolean, val error: String?)
internal class StudioSample(val atMillis: Long?, val cpuLoad: Double?, val gpuLoad: Double?, val memoryLoad: Double?, val cpuTemp: Double?, val gpuTemp: Double?)

/** One /v2/status answer. [raw] keeps the sensors array so the existing SensorMath helpers can be reused. */
internal class StudioStatus(
    val raw: JSONObject,
    val computer: String,
    val ageSeconds: Double,
    val sampledAtMillis: Long?,
    val workspaceRevision: Long?,
    val audio: StudioAudio?,
    val media: StudioMedia?,
    val history: List<StudioSample>,
    val sensorElevated: Boolean?,
    val warning: String?,
    /** Page ids mapped to the Windows foreground app (at most one per profile). */
    val autoPages: List<String> = emptyList(),
    /** Whether the PC holds a Spotify sign-in; the token itself never reaches the phone. */
    val spotify: Boolean = false,
    /** False when the PC's Spotify sign-in predates the liked/top permissions and needs one reconnect. */
    val spotifyScopes: Boolean = false,
    /** Whether the Spotify desktop app process is running on the PC. */
    val spotifyRunning: Boolean = false
)

/** [panel] is the host's stable integration key ("spotify") for apps that have a phone page; null otherwise. */
internal class StudioApp(val id: String, val name: String, val kind: String, val panel: String? = null) {
    val search: String = name.lowercase(Locale("tr", "TR"))
    val kindLabel: String get() = when (kind) {
        "store" -> "Microsoft Store uygulaması"; "desktop" -> "Masaüstü uygulaması"; "shortcut" -> "Başlat menüsü kısayolu"
        "portable" -> "Taşınabilir uygulama"; else -> "Uygulama"
    }
}

internal class StudioCatalog(val items: List<StudioApp>, val loaded: Boolean, val loading: Boolean, val error: String?) {
    val byId: Map<String, StudioApp> by lazy { items.associateBy { it.id } }
    companion object { val EMPTY = StudioCatalog(emptyList(), loaded = false, loading = false, error = null) }
}

// --- Local persistence -------------------------------------------------------------------------------------

/** Validated workspace cache per computer (atomic temp-file replace). Never stores pairing secrets. */
internal class StudioCache(context: Context, hostKey: String) {
    private val folder = File(context.filesDir, "studio")
    private val file = File(folder, "workspace-$hostKey.json")

    fun load(): StudioWorkspace? = try {
        if (!file.isFile || file.length() > Api.MAX_RESPONSE_BYTES) null
        else StudioJson.parseWorkspace(JSONObject(file.readText(Charsets.UTF_8))).takeIf { !it.needsImport }
    } catch (_: Exception) { null }

    /** Call off the main thread. */
    fun store(workspace: StudioWorkspace) {
        try {
            folder.mkdirs()
            val temporary = File(folder, file.name + ".tmp")
            temporary.writeText(workspace.toJson().toString(), Charsets.UTF_8)
            if (!temporary.renameTo(file)) { file.delete(); temporary.renameTo(file) }
        } catch (_: Exception) { /* cache is best effort; the host copy stays authoritative */ }
    }
}

/** Phone-local profile/page choice per computer; only the default comes from selectedProfileId. */
internal class StudioSelection(private val storage: SharedPreferences, private val hostKey: String) {
    var profileId: String
        get() = storage.getString("profile_$hostKey", "") ?: ""
        set(value) { storage.edit().putString("profile_$hostKey", value).apply() }
    var pageId: String
        get() = storage.getString("page_$hostKey", "") ?: ""
        set(value) { storage.edit().putString("page_$hostKey", value).apply() }
}

/** Reads (never writes) the 0.3 phone profiles for the one-time host import; the old preferences are retained. */
internal object StudioLegacy {
    fun importBody(context: Context): JSONObject {
        val storage = context.getSharedPreferences("deck_profiles", Context.MODE_PRIVATE)
        val profiles = JSONArray()
        try {
            val raw = JSONArray(storage.getString("profiles", "[]") ?: "[]")
            for (i in 0 until minOf(raw.length(), StudioRules.MAX_PROFILES)) (raw.opt(i) as? JSONObject)?.let { profiles.put(it) }
        } catch (_: Exception) { /* unreadable legacy data imports as an empty list; the host then creates its default */ }
        return JSONObject().put("profiles", profiles).put("selectedId", storage.getString("selected", "") ?: "")
    }
}

// --- Human text ---------------------------------------------------------------------------------------------

internal object StudioText {
    fun kindName(kind: String): String = when (kind) {
        "app" -> "Uygulama"; "legacyApp" -> "Eski uygulama"; "url" -> "Web sitesi"; "folder" -> "Klasör"; "hotkey" -> "Klavye kısayolu"
        "media" -> "Medya"; "screenshot" -> "Ekran görüntüsü"; "memoryClean" -> "RAM temizliği"; "sequence" -> "Çoklu eylem"
        "delay" -> "Bekle"; "none" -> "Atanmadı"; else -> "Bilinmeyen eylem"
    }

    fun mediaName(target: String): String = when (target) {
        "playPause" -> "Oynat / Duraklat"; "next" -> "Sonraki"; "previous" -> "Önceki"; "mute" -> "Sesi kapat / aç"
        "volumeDown" -> "Ses −"; "volumeUp" -> "Ses +"; "microphone" -> "Mikrofon aç / kapat"; else -> target
    }

    fun describe(action: StudioAction, catalog: StudioCatalog?): String = when (action.kind) {
        "app" -> catalog?.byId?.get(action.target)?.name ?: if (catalog?.loaded == true) "Uygulama bulunamadı" else "Uygulama"
        "legacyApp" -> action.target.substringAfterLast('\\').ifBlank { "Eski uygulama" }
        "url" -> action.target.removePrefix("https://").removePrefix("http://").take(48)
        "folder" -> action.target.trimEnd('\\', '/').substringAfterLast('\\').ifBlank { action.target }.take(48)
        "hotkey" -> action.target
        "media" -> mediaName(action.target)
        "sequence" -> "${action.steps.size} adım"
        "delay" -> "${action.delayMs} ms"
        else -> kindName(action.kind)
    }

    /** Default label for an action, used only when the user has not typed a custom label. */
    fun suggestedLabel(action: StudioAction, catalog: StudioCatalog?): String = when (action.kind) {
        "app" -> catalog?.byId?.get(action.target)?.name ?: "Uygulama"
        "media" -> mediaName(action.target)
        "url" -> try { java.net.URI(action.target.trim()).host?.removePrefix("www.") } catch (_: Exception) { null } ?: "Web sitesi"
        "folder" -> describe(action, catalog)
        "hotkey" -> action.target.ifBlank { "Kısayol" }
        "none" -> "Yeni tuş"
        else -> kindName(action.kind)
    }.take(StudioRules.LABEL_MAX).ifBlank { "Yeni tuş" }
}

internal object StudioErrors {
    fun readable(ex: Throwable): String = when (ex) {
        is ApiError -> ex.message ?: "Bağlantı hatası"
        is StudioFormatException -> ex.message ?: "Bilgisayar yanıtı okunamadı."
        is javax.net.ssl.SSLException -> "Sertifika doğrulanamadı. Bilgisayar kimliğini ve telefon tarihini kontrol et."
        is java.net.SocketTimeoutException -> "Bilgisayar zamanında yanıt vermedi."
        is java.net.ConnectException -> "USB bağlantısı yok · Bilgisayarda USB bağla'ya bas"
        is org.json.JSONException -> "Bilgisayar yanıtı okunamadı."
        else -> ex.message?.take(200) ?: "Bağlantı kurulamadı"
    }

    fun classify(ex: Throwable): LinkIssue = when (ex) {
        is ApiError -> if (ex.status == 401 || ex.status == 403) LinkIssue.AUTH else LinkIssue.OTHER
        is javax.net.ssl.SSLException -> LinkIssue.CERT
        is java.net.SocketTimeoutException -> LinkIssue.TIMEOUT
        is java.net.ConnectException -> LinkIssue.NO_USB
        else -> LinkIssue.OTHER
    }
}

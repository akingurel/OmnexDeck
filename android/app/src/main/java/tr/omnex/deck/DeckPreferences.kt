package tr.omnex.deck

import android.content.SharedPreferences
import org.json.JSONArray
import org.json.JSONObject
import java.util.UUID

class DeckPreferences(private val storage: SharedPreferences) {
    val profiles = mutableListOf<DeckProfile>()
    var selectedId = ""
        private set
    val selected: DeckProfile get() = profiles.firstOrNull { it.id == selectedId } ?: profiles.first()

    init {
        try {
            val values = JSONArray(storage.getString("profiles", "[]"))
            for (i in 0 until minOf(values.length(), 20)) {
                val item = values.getJSONObject(i)
                val slots = item.optJSONArray("slots") ?: JSONArray()
                val parsed = (0 until minOf(slots.length(), 8)).map { index ->
                    val slot = slots.getJSONObject(index)
                    DeckSlot(slot.optString("action"), slot.optString("label"), slot.optString("icon"), slot.optString("palette"))
                }
                val id = item.optString("id").takeIf { it.isNotBlank() } ?: UUID.randomUUID().toString()
                if (profiles.none { it.id == id }) profiles.add(DeckProfile(id, item.optString("name"), parsed).normalized())
            }
        } catch (_: Exception) { profiles.clear() }
        if (profiles.isEmpty()) profiles.add(DeckProfile(UUID.randomUUID().toString(), "Masaüstü", defaultSlots()))
        // Upgrade only the untouched original visual preset; retain customized profiles verbatim.
        if(storage.getInt("visualDefaultsVersion",0)<1) {
            val oldDefaults=defaultSlots().toMutableList().apply { this[0]=this[0].copy(icon="app") }
            profiles.indices.forEach { index ->
                val profile=profiles[index]
                if(profile.name=="Masaüstü" && profile.slots==oldDefaults) profiles[index]=profile.copy(slots=defaultSlots())
            }
            storage.edit().putInt("visualDefaultsVersion",1).apply()
        }
        selectedId = storage.getString("selected", "") ?: ""
        if (profiles.none { it.id == selectedId }) selectedId = profiles.first().id
        save()
    }

    fun select(id: String) { if (profiles.any { it.id == id }) { selectedId = id; save() } }
    fun create(name: String) {
        if (profiles.size >= 20) return
        val profile = DeckProfile(UUID.randomUUID().toString(), name, defaultSlots()).normalized()
        profiles.add(profile); selectedId = profile.id; save()
    }
    fun rename(name: String) { replace(selected.copy(name = name)) }
    fun deleteSelected() {
        if (profiles.size <= 1) return
        profiles.removeAll { it.id == selectedId }; selectedId = profiles.first().id; save()
    }
    fun editSlot(index: Int, slot: DeckSlot) {
        if (index !in 0..7) return
        val slots = selected.slots.toMutableList(); slots[index] = slot.normalized(); replace(selected.copy(slots = slots))
    }
    private fun replace(profile: DeckProfile) {
        val index = profiles.indexOfFirst { it.id == profile.id }
        if (index >= 0) { profiles[index] = profile.normalized(); save() }
    }
    private fun save() {
        val values = JSONArray()
        profiles.forEach { profile ->
            val slots = JSONArray()
            profile.slots.forEach { slots.put(JSONObject().put("action", it.action).put("label", it.label).put("icon", it.icon).put("palette", it.palette)) }
            values.put(JSONObject().put("id", profile.id).put("name", profile.name).put("slots", slots))
        }
        storage.edit().putString("profiles", values.toString()).putString("selected", selectedId).apply()
    }
}

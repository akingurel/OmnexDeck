package tr.omnex.deck

val ACTION_IDS = listOf("app1", "app2", "app3", "app4", "playPause", "mute", "volumeDown", "volumeUp", "memoryClean")
val ICON_IDS = listOf("app", "globe", "code", "music", "capture", "play", "mute", "minus", "plus", "ram")
val PALETTE_IDS = listOf("navy", "blue", "coral", "mint")
fun defaultSlots() = listOf(
    DeckSlot("app1", "", "globe", "blue"), DeckSlot("app2", "", "code", "navy"),
    DeckSlot("app3", "", "music", "navy"), DeckSlot("app4", "", "capture", "blue"),
    DeckSlot("playPause", "", "play", "blue"), DeckSlot("mute", "", "mute", "coral"),
    DeckSlot("volumeDown", "", "minus", "navy"), DeckSlot("volumeUp", "", "plus", "mint")
)

data class DeckSlot(val action: String, val label: String, val icon: String, val palette: String) {
    fun normalized(): DeckSlot = copy(
        action = action.takeIf { it in ACTION_IDS } ?: "",
        label = label.trim().replace(Regex("[\\p{Cntrl}]"), " ").take(22),
        icon = icon.takeIf { it in ICON_IDS } ?: "app",
        palette = palette.takeIf { it in PALETTE_IDS } ?: "navy"
    )
}
data class DeckProfile(val id: String, val name: String, val slots: List<DeckSlot>) {
    fun normalized(): DeckProfile {
        val defaults = defaultSlots()
        return copy(
            name = name.trim().replace(Regex("[\\p{Cntrl}]"), " ").take(24).ifBlank { "Profil" },
            slots = (0..7).map { (slots.getOrNull(it) ?: defaults[it]).normalized() }
        )
    }
}

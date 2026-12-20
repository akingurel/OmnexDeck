package tr.omnex.deck

import org.junit.Assert.*
import org.junit.Test

class DeckProfileTest {
    @Test fun invalidActionsCannotBecomeExecutablePaths() {
        val slot = DeckSlot("C:/Windows/calc.exe", "  My app  ", "bad", "bad").normalized()
        assertEquals("", slot.action)
        assertEquals("My app", slot.label)
        assertEquals("app", slot.icon)
        assertEquals("navy", slot.palette)
    }
    @Test fun normalizationPreservesValidCustomAssignmentsAndEightPositions() {
        val profile = DeckProfile("id", "  Work  ", listOf(DeckSlot("mute", "Quiet", "music", "mint"))).normalized()
        assertEquals("Work", profile.name)
        assertEquals(8, profile.slots.size)
        assertEquals(DeckSlot("mute", "Quiet", "music", "mint"), profile.slots[0])
        assertEquals("app2", profile.slots[1].action)
    }
    @Test fun labelsAndProfileNamesHaveSafeBounds() {
        assertEquals(22, DeckSlot("app1", "x".repeat(100), "app", "blue").normalized().label.length)
        assertEquals(24, DeckProfile("id", "x".repeat(100), emptyList()).normalized().name.length)
    }
}

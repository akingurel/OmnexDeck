package tr.omnex.deck

import org.junit.Assert.*
import org.junit.Test

class StudioRulesTest {
    @Test fun windowsKeyNamesAreIndependentOfTurkishCase() {
        val previous = java.util.Locale.getDefault()
        try { java.util.Locale.setDefault(java.util.Locale("tr", "TR")); assertNull(StudioRules.hotkeyError("win+shift+s")) }
        finally { java.util.Locale.setDefault(previous) }
    }
    @Test fun malformedKeyChordsAreRejected() {
        assertNotNull(StudioRules.hotkeyError("CTRL+CTRL+A"))
        assertNotNull(StudioRules.hotkeyError("CTRL+SHIFT"))
        assertNotNull(StudioRules.hotkeyError("CTRL+UNKNOWN"))
    }
    @Test fun websiteTargetsCannotBeShellOrCredentialUrls() {
        assertFalse(StudioRules.urlValid("javascript:alert(1)"))
        assertFalse(StudioRules.urlValid("file:///C:/Windows/cmd.exe"))
        assertFalse(StudioRules.urlValid("https://name:password@example.com"))
        assertTrue(StudioRules.urlValid("https://example.com/a?q=b"))
    }
    @Test fun nestedLongAndIncompleteSequencesAreRejected() {
        assertNotNull(StudioRules.actionError(StudioAction("sequence", steps=listOf(StudioAction("sequence", steps=listOf(StudioAction("screenshot"))))), true))
        assertNotNull(StudioRules.actionError(StudioAction("sequence", steps=List(7){StudioAction("delay", delayMs=5000)}), true))
        assertNotNull(StudioRules.actionError(StudioAction("sequence", steps=listOf(StudioAction("none"))), true))
        assertNull(StudioRules.actionError(StudioAction("sequence", steps=listOf(StudioAction("hotkey", "CTRL+C"), StudioAction("delay", delayMs=250))), true))
    }
    @Test fun editingOneTileDoesNotChangeOtherPagesOrOriginalSnapshot() {
        val a=StudioTile("a","First","app","blue",0,0,1,1,StudioAction())
        val b=a.copy(id="b",label="Second")
        val original=StudioWorkspace(5,"p",listOf(StudioProfile("p","Work",listOf(StudioPage("one","One",listOf(a)),StudioPage("two","Two",listOf(b))))))
        val draft=original.withTile("one",a.copy(label="Edited"))
        assertEquals("First",original.locate("a")!!.third.label)
        assertEquals("Edited",draft.locate("a")!!.third.label)
        assertEquals("Second",draft.locate("b")!!.third.label)
        assertEquals(5,draft.revision)
    }
    @Test fun importedIconsCannotUsePathTraversal() {
        assertFalse(StudioRules.validIcon("asset:../secret"))
        assertTrue(StudioRules.validIcon("asset:abc123"))
    }
}

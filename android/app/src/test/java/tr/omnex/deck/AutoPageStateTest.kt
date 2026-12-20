package tr.omnex.deck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class AutoPageStateTest {
    private val pages = listOf("home", "code", "music")

    @Test fun switchesToMappedPageAndReturns() {
        val s = AutoPageState()
        assertEquals("code", s.onStatus(listOf("code"), pages, "home"))
        assertNull("same app again changes nothing", s.onStatus(listOf("code"), pages, "code"))
        assertEquals("home", s.onStatus(emptyList(), pages, "code"))
    }

    @Test fun manualChoiceIsRespected() {
        val s = AutoPageState()
        s.onStatus(listOf("code"), pages, "home")
        assertNull("user stays on chosen page while app is unchanged", s.onStatus(listOf("code"), pages, "music"))
        assertNull("no return after the user moved by hand", s.onStatus(emptyList(), pages, "music"))
    }

    @Test fun chainOfMappedAppsReturnsToOriginalPage() {
        val s = AutoPageState()
        s.onStatus(listOf("code"), pages, "home")
        assertEquals("music", s.onStatus(listOf("music"), pages, "code"))
        assertEquals("home", s.onStatus(emptyList(), pages, "music"))
    }

    @Test fun ignoresPagesOfOtherProfilesAndFirstUnmappedStatus() {
        val s = AutoPageState()
        assertNull(s.onStatus(emptyList(), pages, "home"))
        assertNull(s.onStatus(listOf("otherProfilePage"), pages, "home"))
        assertEquals("code", s.onStatus(listOf("otherProfilePage", "code"), pages, "home"))
    }

    @Test fun alreadyOnMappedPageDoesNotPlanReturn() {
        val s = AutoPageState()
        assertNull(s.onStatus(listOf("code"), pages, "code"))
        assertNull(s.onStatus(emptyList(), pages, "code"))
    }
}

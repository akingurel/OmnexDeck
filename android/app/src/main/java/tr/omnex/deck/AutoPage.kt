package tr.omnex.deck

/**
 * Follows the Windows foreground application. The host sends only the ids of pages mapped to the app in front.
 * Switching happens on a change only, so a page the user picks by hand stays until the next app change.
 * Leaving a mapped app returns to the page that was open before the automatic switch, unless the user moved meanwhile.
 */
internal class AutoPageState {
    private var lastTarget: String? = null
    private var seen = false
    private var returnPageId: String? = null
    private var autoPageId: String? = null

    /** Returns the page to show now, or null to leave the screen as it is. */
    fun onStatus(autoPages: List<String>, profilePages: List<String>, currentPageId: String): String? {
        val target = autoPages.firstOrNull { it in profilePages }
        if (seen && target == lastTarget) return null
        seen = true; lastTarget = target
        if (target != null) {
            if (target == currentPageId) { autoPageId = null; returnPageId = null; return null }
            // Moving between two mapped apps keeps the original page to return to.
            if (autoPageId == null || currentPageId != autoPageId) returnPageId = currentPageId
            autoPageId = target
            return target
        }
        val back = returnPageId.takeIf { autoPageId != null && currentPageId == autoPageId && it in profilePages }
        autoPageId = null; returnPageId = null
        return back
    }
}

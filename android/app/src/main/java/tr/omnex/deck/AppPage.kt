package tr.omnex.deck

import android.view.View

/**
 * A full-screen control surface for one Windows application, shown in place of the deck (not a Dialog), so the
 * activity's immersive mode applies. Opened from the app's own tile; the host maps catalog ids to a stable [key].
 * To add an app: give it a host integration key (StudioServices.PanelFor), add it to [AppPages.KNOWN] and [AppPages.create].
 */
internal interface AppPage {
    val key: String
    val view: View
    /** Page became visible: start polling. */
    fun onShow()
    /** Page left or activity paused: stop polling, keep caches. */
    fun onHide()
    fun refresh(state: StudioState)
    /** Returns true when the page handled back itself (e.g. leaving an opened playlist). */
    fun onBack(): Boolean = false
}

internal object AppPages {
    val KNOWN = setOf("spotify")
    fun create(key: String, host: StudioHost): AppPage? = when (key) {
        "spotify" -> SpotifyPage(host)
        else -> null
    }
}

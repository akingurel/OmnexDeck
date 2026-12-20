package tr.omnex.deck

import org.junit.Assert.*
import org.junit.Test

class CleanupWaitTest {
    @Test fun waitingStartsAtCompletionAndExpiresAtThirtySeconds() {
        val wait = CleanupWait()
        assertEquals(0, wait.secondsRemaining(100))
        wait.completed(100)
        assertEquals(30, wait.secondsRemaining(100))
        assertEquals(1, wait.secondsRemaining(30099))
        assertEquals(0, wait.secondsRemaining(30100))
    }
    @Test fun newerResponseRestartsTheConservativeRetryWindow() {
        val wait = CleanupWait()
        wait.completed(100)
        wait.completed(15100)
        assertEquals(30, wait.secondsRemaining(15100))
        assertEquals(15, wait.secondsRemaining(30100))
    }
}

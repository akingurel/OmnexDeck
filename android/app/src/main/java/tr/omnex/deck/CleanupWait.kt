package tr.omnex.deck

/** Local retry hint only; the host remains authoritative. Call with a monotonic clock. */
internal class CleanupWait {
    private var until = 0L
    fun completed(now: Long) { until = now + 30_000L }
    fun secondsRemaining(now: Long): Int = ((until - now).coerceAtLeast(0) + 999L).div(1000L).toInt()
}

package tr.omnex.deck

/** Scheduling only; never launches an application or changes a binding. */
internal object CatalogRefreshPolicy {
    fun shouldRefresh(connected: Boolean, loading: Boolean, ready: Boolean, lastAttemptMs: Long, nowMs: Long): Boolean =
        connected && !loading && (lastAttemptMs < 0 || nowMs - lastAttemptMs >= if (ready) 60_000L else 5_000L)
}

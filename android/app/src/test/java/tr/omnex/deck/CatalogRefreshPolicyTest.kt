package tr.omnex.deck

import org.junit.Assert.*
import org.junit.Test

class CatalogRefreshPolicyTest {
    @Test fun emptyStartupCatalogIsRetriedWithoutDisconnecting() {
        assertTrue(CatalogRefreshPolicy.shouldRefresh(true, false, false, 1000, 6000))
    }
    @Test fun restoredBindingsMissingFromCachedCatalogTriggerRetry() {
        assertFalse(CatalogRefreshPolicy.shouldRefresh(true, false, false, 1000, 5999))
        assertTrue(CatalogRefreshPolicy.shouldRefresh(true, false, false, 1000, 6000))
    }
    @Test fun healthyCatalogRefreshesToNoticeInstalledAndRemovedApps() {
        assertFalse(CatalogRefreshPolicy.shouldRefresh(true, false, true, 1000, 60999))
        assertTrue(CatalogRefreshPolicy.shouldRefresh(true, false, true, 1000, 61000))
    }
    @Test fun offlineAndInFlightRequestsNeverDuplicateWork() {
        assertFalse(CatalogRefreshPolicy.shouldRefresh(false, false, false, -1, 90000))
        assertFalse(CatalogRefreshPolicy.shouldRefresh(true, true, false, -1, 90000))
        assertTrue(CatalogRefreshPolicy.shouldRefresh(true, false, false, -1, 1000))
    }
}

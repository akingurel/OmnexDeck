package tr.omnex.deck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class PrimaryTemperatureTest {
    @Test fun gpuUsesCoreNotHotSpot() =
        assertEquals(42.0, SensorMath.selectPrimary("Gpu", listOf("GPU Core" to 42.0, "GPU Hot Spot" to 50.4, "GPU Memory Junction" to 46.0))!!, 0.0)

    @Test fun gpuWithoutCoreIsUnreadable() =
        assertNull(SensorMath.selectPrimary("Gpu", listOf("GPU Hot Spot" to 50.4, "GPU Memory Junction" to 46.0)))

    @Test fun cpuUsesTctlTdie() =
        assertEquals(74.25, SensorMath.selectPrimary("Cpu", listOf("CCD1 (Tdie)" to 71.25, "Core (Tctl/Tdie)" to 74.25))!!, 0.0)
}

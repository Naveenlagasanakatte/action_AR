using LightWars.Core;

namespace LightWars.Platform
{
    /// <summary>
    /// Normalizes Apple NSProcessInfo.ThermalState (0..3) and Android PowerManager thermal status (0..6)
    /// into LightWars ThermalLevel. Unknown values map to the most cautious level (Critical).
    /// </summary>
    public static class ThermalNormalization
    {
        // NSProcessInfoThermalState: Nominal=0, Fair=1, Serious=2, Critical=3
        public static ThermalLevel FromIosThermalState(int nsThermalState) => nsThermalState switch
        {
            0 => ThermalLevel.None,
            1 => ThermalLevel.Light,
            2 => ThermalLevel.Severe,
            3 => ThermalLevel.Critical,
            _ => ThermalLevel.Critical
        };

        // Android PowerManager.THERMAL_STATUS_*:
        // NONE=0, LIGHT=1, MODERATE=2, SEVERE=3, CRITICAL=4, EMERGENCY=5, SHUTDOWN=6
        public static ThermalLevel FromAndroidThermalStatus(int androidStatus) => androidStatus switch
        {
            0 => ThermalLevel.None,
            1 => ThermalLevel.Light,
            2 => ThermalLevel.Moderate,
            3 => ThermalLevel.Severe,
            4 or 5 or 6 => ThermalLevel.Critical,
            _ => ThermalLevel.Critical
        };

        /// <summary>API 24-28 fallback using battery temperature in Celsius.</summary>
        public static ThermalLevel FromBatteryTempFallback(float tempCelsius)
        {
            if (float.IsNaN(tempCelsius)) return ThermalLevel.None;
            if (tempCelsius >= 45.0f) return ThermalLevel.Critical;
            if (tempCelsius >= 42.0f) return ThermalLevel.Severe;
            if (tempCelsius >= 39.0f) return ThermalLevel.Moderate;
            if (tempCelsius >= 36.0f) return ThermalLevel.Light;
            return ThermalLevel.None;
        }
    }
}

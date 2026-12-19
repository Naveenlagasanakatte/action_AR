#!/usr/bin/env bash
set -euo pipefail

OUT_CSV="${1:-android_soak_adb.csv}"
PKG="${2:-com.lightwars.ar}"

echo "time_s,thermal_status,batt_level,batt_temp_tenths_c,pss_kb" > "$OUT_CSV"
START_TS=$(date +%s)

while true; do
  NOW=$(date +%s)
  ELAPSED=$((NOW - START_TS))
  THERM=$(adb shell dumpsys thermalservice 2>/dev/null | awk -F': ' '/Thermal Status/{print $2; exit}' | tr -d '\r' || echo "NA")
  BATT_LVL=$(adb shell dumpsys battery 2>/dev/null | awk -F': ' '/level:/{print $2; exit}' | tr -d '\r' || echo "NA")
  BATT_TMP=$(adb shell dumpsys battery 2>/dev/null | awk -F': ' '/temperature:/{print $2; exit}' | tr -d '\r' || echo "NA")
  PSS=$(adb shell dumpsys meminfo "$PKG" 2>/dev/null | awk '/TOTAL PSS:/{print $3; exit}' | tr -d '\r' || echo "NA")
  echo "${ELAPSED},${THERM},${BATT_LVL},${BATT_TMP},${PSS}" >> "$OUT_CSV"
  sleep 10
done

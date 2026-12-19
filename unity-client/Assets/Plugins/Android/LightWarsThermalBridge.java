package com.lightwars.ar;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.os.BatteryManager;
import android.os.Build;
import android.os.PowerManager;

public final class LightWarsThermalBridge {
    private static volatile int sThermalStatus = 0;
    private static volatile float sThermalHeadroom = Float.NaN;
    private static volatile boolean sPowerSaveMode = false;
    private static volatile float sBatteryTempC = Float.NaN;
    private static volatile float sBatteryLevel01 = -1.0f;
    private static boolean sInitialized = false;
    private static PowerManager sPowerManager = null;
    private static long sLastHeadroomMs = 0L;

    public static void init(final Context context) {
        if (sInitialized || context == null) return;
        sInitialized = true;
        final Context appCtx = context.getApplicationContext();
        sPowerManager = (PowerManager) appCtx.getSystemService(Context.POWER_SERVICE);

        if (sPowerManager != null) {
            sPowerSaveMode = sPowerManager.isPowerSaveMode();
            if (Build.VERSION.SDK_INT >= 29) {
                sThermalStatus = sPowerManager.getCurrentThermalStatus();
                sPowerManager.addThermalStatusListener(new PowerManager.OnThermalStatusChangedListener() {
                    @Override
                    public void onThermalStatusChanged(int status) {
                        sThermalStatus = status;
                    }
                });
            }
        }

        IntentFilter filter = new IntentFilter(Intent.ACTION_BATTERY_CHANGED);
        filter.addAction(PowerManager.ACTION_POWER_SAVE_MODE_CHANGED);
        Intent sticky = appCtx.registerReceiver(new BroadcastReceiver() {
            @Override
            public void onReceive(Context ctx, Intent intent) {
                updateFromIntent(intent);
            }
        }, filter);
        if (sticky != null) updateFromIntent(sticky);
    }

    private static void updateFromIntent(Intent intent) {
        String action = intent.getAction();
        if (PowerManager.ACTION_POWER_SAVE_MODE_CHANGED.equals(action) && sPowerManager != null) {
            sPowerSaveMode = sPowerManager.isPowerSaveMode();
            return;
        }
        int tempTenths = intent.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, Integer.MIN_VALUE);
        if (tempTenths != Integer.MIN_VALUE) {
            sBatteryTempC = tempTenths / 10.0f;
        }
        int level = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, -1);
        int scale = intent.getIntExtra(BatteryManager.EXTRA_SCALE, -1);
        if (level >= 0 && scale > 0) {
            sBatteryLevel01 = (float) level / (float) scale;
        }
    }

    public static int getThermalStatus() { return sThermalStatus; }
    public static boolean isPowerSaveMode() { return sPowerSaveMode; }
    public static float getBatteryTempC() { return sBatteryTempC; }
    public static float getBatteryLevel01() { return sBatteryLevel01; }

    // Call at most once per ~5s on API 30+
    public static float pollThermalHeadroom() {
        if (Build.VERSION.SDK_INT >= 30 && sPowerManager != null) {
            long now = System.currentTimeMillis();
            if (now - sLastHeadroomMs >= 5000L) {
                sLastHeadroomMs = now;
                sThermalHeadroom = sPowerManager.getThermalHeadroom(10);
            }
        }
        return sThermalHeadroom;
    }
}

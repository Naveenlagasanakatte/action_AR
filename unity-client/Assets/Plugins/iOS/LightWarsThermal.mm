#import <Foundation/Foundation.h>
#include <stdatomic.h>

static atomic_int sThermalState = 0;
static atomic_bool sLowPowerMode = false;
static bool sRegistered = false;

static void lw_refresh_state(void) {
    NSProcessInfo *info = [NSProcessInfo processInfo];
    if (@available(iOS 11.0, *)) {
        atomic_store(&sThermalState, (int)info.thermalState);
    }
    atomic_store(&sLowPowerMode, info.isLowPowerModeEnabled);
}

extern "C" {

void lw_thermal_init(void) {
    if (sRegistered) return;
    sRegistered = true;
    lw_refresh_state();

    NSNotificationCenter *nc = [NSNotificationCenter defaultCenter];
    if (@available(iOS 11.0, *)) {
        [nc addObserverForName:NSProcessInfoThermalStateDidChangeNotification
                        object:nil
                         queue:nil
                    usingBlock:^(NSNotification *note) { lw_refresh_state(); }];
    }
    [nc addObserverForName:NSProcessInfoPowerStateDidChangeNotification
                    object:nil
                     queue:nil
                usingBlock:^(NSNotification *note) { lw_refresh_state(); }];
}

int lw_thermal_get_state(void) {
    return atomic_load(&sThermalState);
}

bool lw_power_is_low_power_mode(void) {
    return atomic_load(&sLowPowerMode);
}

}

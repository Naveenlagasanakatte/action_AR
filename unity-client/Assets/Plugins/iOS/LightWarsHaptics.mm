#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <CoreHaptics/CoreHaptics.h>

static CHHapticEngine *sEngine = nil;
static UIImpactFeedbackGenerator *sFallback = nil;

static void lw_ensure_engine(void) {
    if (@available(iOS 13.0, *)) {
        if (!CHHapticEngine.capabilitiesForHardware.supportsHaptics) {
            return;
        }
        if (sEngine == nil) {
            NSError *err = nil;
            sEngine = [[CHHapticEngine alloc] initAndReturnError:&err];
            if (err != nil) {
                sEngine = nil;
                return;
            }
            sEngine.stoppedHandler = ^(CHHapticEngineStoppedReason reason) {
                NSError *startErr = nil;
                [sEngine startAndReturnError:&startErr];
            };
            sEngine.resetHandler = ^{
                NSError *startErr = nil;
                [sEngine startAndReturnError:&startErr];
            };
        }
        NSError *startErr = nil;
        [sEngine startAndReturnError:&startErr];
    }
}

extern "C" {

bool lw_haptics_is_supported(void) {
    if (@available(iOS 13.0, *)) {
        if (CHHapticEngine.capabilitiesForHardware.supportsHaptics) {
            return true;
        }
    }
    return UIDevice.currentDevice.userInterfaceIdiom == UIUserInterfaceIdiomPhone;
}

void lw_haptics_play_waveform(const long *timingsMs, const int *amplitudes, int count, float scale) {
    if (timingsMs == NULL || amplitudes == NULL || count <= 0) return;

    if (@available(iOS 13.0, *)) {
        if (CHHapticEngine.capabilitiesForHardware.supportsHaptics) {
            lw_ensure_engine();
            if (sEngine != nil) {
                NSMutableArray<CHHapticEvent *> *events = [NSMutableArray arrayWithCapacity:(NSUInteger)count];
                double cursorSec = 0.0;
                for (int i = 0; i < count; i++) {
                    double durSec = (double)timingsMs[i] / 1000.0;
                    float amp = ((float)amplitudes[i] / 255.0f) * scale;
                    if (amp > 0.01f) {
                        CHHapticEventParameter *intensity = [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:fminf(1.0f, amp)];
                        CHHapticEventParameter *sharpness = [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticSharpness value:0.65f];
                        CHHapticEvent *ev = [[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticTransient parameters:@[intensity, sharpness] relativeTime:cursorSec duration:durSec];
                        [events addObject:ev];
                    }
                    cursorSec += durSec;
                }
                NSError *err = nil;
                CHHapticPattern *pattern = [[CHHapticPattern alloc] initWithEvents:events parameters:@[] error:&err];
                if (pattern != nil && err == nil) {
                    id<CHHapticPatternPlayer> player = [sEngine createPlayerWithPattern:pattern error:&err];
                    [player startAtTime:CHHapticTimeImmediate error:&err];
                    return;
                }
            }
        }
    }

    if (UIDevice.currentDevice.userInterfaceIdiom == UIUserInterfaceIdiomPhone) {
        if (sFallback == nil) {
            sFallback = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleMedium];
        }
        [sFallback impactOccurred];
    }
}

void lw_haptics_stop(void) {
    if (@available(iOS 13.0, *)) {
        if (sEngine != nil) {
            [sEngine stopWithCompletionHandler:nil];
        }
    }
}

}

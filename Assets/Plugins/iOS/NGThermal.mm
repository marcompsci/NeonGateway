// Thermal state for Neon Getaway's battery/heat response (Assets/Game/Render/PowerMode.cs).
// ProcessInfo.thermalState: 0 nominal, 1 fair, 2 serious, 3 critical. Read-only, no permission needed.
#import <Foundation/Foundation.h>

extern "C" {
int NGThermalState(void) {
    return (int)[[NSProcessInfo processInfo] thermalState];
}
}

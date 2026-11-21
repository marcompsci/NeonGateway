// Haptics for Neon Getaway: Taptic Engine taps through UIKit's feedback generators.
// Called from C# (Assets/Game/Meta/Haptics.cs) on the main thread. No permissions needed.
#import <UIKit/UIKit.h>

static UIImpactFeedbackGenerator *NGImpact[3];
static UINotificationFeedbackGenerator *NGNotify;
static UISelectionFeedbackGenerator *NGSelect;

static UIImpactFeedbackGenerator *NGImpactFor(int style) {
    if (style < 0) style = 0;
    if (style > 2) style = 2;
    if (NGImpact[style] == nil) {
        UIImpactFeedbackStyle s = style == 0 ? UIImpactFeedbackStyleLight
                                : style == 1 ? UIImpactFeedbackStyleMedium : UIImpactFeedbackStyleHeavy;
        NGImpact[style] = [[UIImpactFeedbackGenerator alloc] initWithStyle:s];
    }
    return NGImpact[style];
}

extern "C" {
// style 0 light, 1 medium, 2 heavy; intensity 0...1.
void NGHapticImpact(int style, float intensity) {
    UIImpactFeedbackGenerator *g = NGImpactFor(style);
    if (intensity < 0) intensity = 0;
    if (intensity > 1) intensity = 1;
    [g impactOccurredWithIntensity:intensity];
    [g prepare];
}

// type 0 success, 1 warning, 2 error.
void NGHapticNotify(int type) {
    if (NGNotify == nil) NGNotify = [[UINotificationFeedbackGenerator alloc] init];
    UINotificationFeedbackType t = type == 0 ? UINotificationFeedbackTypeSuccess
                                 : type == 1 ? UINotificationFeedbackTypeWarning : UINotificationFeedbackTypeError;
    [NGNotify notificationOccurred:t];
    [NGNotify prepare];
}

void NGHapticSelection(void) {
    if (NGSelect == nil) NGSelect = [[UISelectionFeedbackGenerator alloc] init];
    [NGSelect selectionChanged];
    [NGSelect prepare];
}
}

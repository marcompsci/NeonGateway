// Game Center for Neon Getaway (round 9): sign-in, leaderboard scores, achievement progress and Apple's Game Center
// screens, through GameKit. Round 10: the local player's OWN rank on one leaderboard (NGGCLoadLocalRank; never anyone
// else's entries). Called from C# (Assets/Game/Online/NativeGameCenter.cs) on the main thread; every call
// returns at once and GameKit's answers go back to Unity with UnitySendMessage on the main thread (object
// "NGGameCenter", Assets/Game/Online/NativeGameCenter.cs → GameCenterRunner). Nothing here blocks.
//
// Game Center is the only online part of the game. It talks only to Apple's Game Center service through GameKit:
// no other networking, no analytics, no permissions. It is off unless the build was made with the Game Center
// capability: Assets/Editor/NGPostBuild.cs sets Info.plist NGGameCenter = YES together with the
// com.apple.developer.game-center entitlement (docs/GAME_CENTER_SETUP.md). Without it NGGCAvailable() is 0 and
// the game never asks GameKit anything.
#import <UIKit/UIKit.h>
#import <GameKit/GameKit.h>
#include "UnityInterface.h"   // UnitySendMessage, UnityGetGLViewController

static NSString *NGGCReceiver = @"NGGameCenter";
static BOOL NGGCHandlerSet = NO;
static BOOL NGGCPromptShown = NO;     // Apple's sign-in screen is shown at most once on its own per launch
static BOOL NGGCPromptAllowed = NO;   // the C# side said it may be shown (first sign-in, or a tap in Settings)
static UIViewController *NGGCPendingLogin = nil;

static void NGGCSend(NSString *method, NSString *msg) {
    NSString *m = [method copy], *s = [msg ?: @"" copy];
    dispatch_async(dispatch_get_main_queue(), ^{
        UnitySendMessage([NGGCReceiver UTF8String], [m UTF8String], [s UTF8String]);
    });
}

static UIViewController *NGGCTop(void) {
    UIViewController *top = UnityGetGLViewController();
    while (top.presentedViewController != nil && !top.presentedViewController.isBeingDismissed) top = top.presentedViewController;
    return top;
}

static void NGGCPresent(UIViewController *vc) {
    UIViewController *top = NGGCTop();
    if (top == nil || vc == nil || vc.presentingViewController != nil) return;
    [top presentViewController:vc animated:YES completion:nil];
}

static void NGGCReportAuth(NSError *error) {
    GKLocalPlayer *me = [GKLocalPlayer localPlayer];
    if (me.isAuthenticated) {
        NGGCPendingLogin = nil;
        // No floating Game Center button over the HUD: the game opens Game Center from Settings and the phone.
        if (@available(iOS 14.0, *)) [GKAccessPoint shared].active = NO;
        NSString *alias = me.alias.length > 0 ? me.alias : me.displayName;
        NGGCSend(@"OnGCAuth", [NSString stringWithFormat:@"1\t%@", [alias stringByReplacingOccurrencesOfString:@"\t" withString:@" "] ?: @""]);
    } else {
        NSString *why = error != nil ? [NSString stringWithFormat:@"error %ld", (long)error.code] : @"signed out";
        NGGCSend(@"OnGCAuth", [NSString stringWithFormat:@"0\t%@", why]);
    }
}

@interface NGGCDelegate : NSObject <GKGameCenterControllerDelegate>
@end
@implementation NGGCDelegate
- (void)gameCenterViewControllerDidFinish:(GKGameCenterViewController *)controller {
    [controller dismissViewControllerAnimated:YES completion:^{ NGGCSend(@"OnGCClosed", @""); }];
}
@end
static NGGCDelegate *NGGCDelegateInstance = nil;

extern "C" {

// 1 when this build has the Game Center capability (set by the iOS post-process), else 0.
int NGGCAvailable(void) {
    id flag = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"NGGameCenter"];
    return [flag respondsToSelector:@selector(boolValue)] && [flag boolValue] ? 1 : 0;
}

// Asks GameKit who the player is. The handler is set once per launch (GameKit calls it again by itself when the
// sign-in state changes, e.g. after the player returns from the Settings app). Apple's sign-in screen is shown at
// most once on its own; after that only when the player taps Game Center in the game (mayPrompt from a tap).
void NGGCAuthenticate(const char *receiver, int mayPrompt) {
    if (!NGGCAvailable()) { NGGCSend(@"OnGCAuth", @"0\tunavailable"); return; }
    if (receiver != NULL) NGGCReceiver = [NSString stringWithUTF8String:receiver];
    if (mayPrompt) NGGCPromptAllowed = YES;
    if (NGGCHandlerSet) {
        GKLocalPlayer *me = [GKLocalPlayer localPlayer];
        if (!me.isAuthenticated && mayPrompt && NGGCPendingLogin != nil) {
            UIViewController *vc = NGGCPendingLogin;
            NGGCPendingLogin = nil;
            NGGCPresent(vc);
        } else {
            NGGCReportAuth(nil);
        }
        return;
    }
    NGGCHandlerSet = YES;
    [GKLocalPlayer localPlayer].authenticateHandler = ^(UIViewController *viewController, NSError *error) {
        dispatch_async(dispatch_get_main_queue(), ^{
            if (viewController != nil) {
                if (NGGCPromptAllowed && !NGGCPromptShown) {
                    NGGCPromptShown = YES;
                    NGGCPresent(viewController);
                } else {
                    NGGCPendingLogin = viewController;   // kept for a tap in Settings; never shown on its own again
                }
                NGGCSend(@"OnGCAuth", @"0\tsign-in needed");
                return;
            }
            NGGCReportAuth(error);
        });
    };
}

void NGGCSubmitScore(const char *leaderboardId, long long value) {
    if (leaderboardId == NULL || ![GKLocalPlayer localPlayer].isAuthenticated) return;
    NSString *board = [NSString stringWithUTF8String:leaderboardId];
    [GKLeaderboard submitScore:(NSInteger)value context:0 player:[GKLocalPlayer localPlayer]
                leaderboardIDs:@[board] completionHandler:^(NSError *error) {
        NGGCSend(@"OnGCScore", [NSString stringWithFormat:@"%@\t%d", board, error == nil ? 1 : 0]);
    }];
}

void NGGCReportAchievement(const char *achievementId, double percent, int banner) {
    if (achievementId == NULL || ![GKLocalPlayer localPlayer].isAuthenticated) return;
    NSString *ident = [NSString stringWithUTF8String:achievementId];
    GKAchievement *a = [[GKAchievement alloc] initWithIdentifier:ident];
    a.percentComplete = percent < 0 ? 0 : (percent > 100 ? 100 : percent);
    a.showsCompletionBanner = banner != 0 && a.percentComplete >= 100;
    [GKAchievement reportAchievements:@[a] withCompletionHandler:^(NSError *error) {
        NGGCSend(@"OnGCAchievement", [NSString stringWithFormat:@"%@\t%d", ident, error == nil ? 1 : 0]);
    }];
}

// view: 0 dashboard, 1 leaderboards, 2 achievements, 3 one leaderboard (leaderboardId, all-time, everyone).
void NGGCShow(int view, const char *leaderboardId) {
    if (!NGGCAvailable() || ![GKLocalPlayer localPlayer].isAuthenticated) { NGGCSend(@"OnGCClosed", @""); return; }
    GKGameCenterViewController *vc = nil;
    NSString *board = leaderboardId != NULL ? [NSString stringWithUTF8String:leaderboardId] : @"";
    if (view == 3 && board.length > 0) {
        vc = [[GKGameCenterViewController alloc] initWithLeaderboardID:board playerScope:GKLeaderboardPlayerScopeGlobal
                                                             timeScope:GKLeaderboardTimeScopeAllTime];
    } else {
        GKGameCenterViewControllerState state = view == 1 ? GKGameCenterViewControllerStateLeaderboards
                                              : view == 2 ? GKGameCenterViewControllerStateAchievements
                                              : GKGameCenterViewControllerStateDashboard;
        vc = [[GKGameCenterViewController alloc] initWithState:state];
    }
    if (NGGCDelegateInstance == nil) NGGCDelegateInstance = [[NGGCDelegate alloc] init];
    vc.gameCenterDelegate = NGGCDelegateInstance;
    NGGCPresent(vc);
}

// Round 10: the local player's own rank on one leaderboard (all-time, everyone), for the State Race invitation.
// Only the local player's entry is requested (loadEntriesForPlayers with just the local player): no other player's name,
// score or rank is downloaded. Answer "id\trank\ttotal\tscore" to OnGCRank; rank 0 = not ranked or it failed (total is 0:
// this request doesn't report the board's size).
void NGGCLoadLocalRank(const char *leaderboardId) {
    NSString *board = leaderboardId != NULL ? [NSString stringWithUTF8String:leaderboardId] : @"";
    GKLocalPlayer *me = [GKLocalPlayer localPlayer];
    if (!NGGCAvailable() || !me.isAuthenticated || board.length == 0) {
        NGGCSend(@"OnGCRank", [NSString stringWithFormat:@"%@\t0\t0\t0", board]);
        return;
    }
    [GKLeaderboard loadLeaderboardsWithIDs:@[board] completionHandler:^(NSArray<GKLeaderboard *> *boards, NSError *error) {
        GKLeaderboard *lb = boards.firstObject;
        if (lb == nil || error != nil) { NGGCSend(@"OnGCRank", [NSString stringWithFormat:@"%@\t0\t0\t0", board]); return; }
        [lb loadEntriesForPlayers:@[[GKLocalPlayer localPlayer]] timeScope:GKLeaderboardTimeScopeAllTime
                completionHandler:^(GKLeaderboardEntry *localPlayerEntry, NSArray<GKLeaderboardEntry *> *localOnly, NSError *err) {
            long long rank = (err == nil && localPlayerEntry != nil) ? (long long)localPlayerEntry.rank : 0;
            long long score = (err == nil && localPlayerEntry != nil) ? (long long)localPlayerEntry.score : 0;
            NGGCSend(@"OnGCRank", [NSString stringWithFormat:@"%@\t%lld\t0\t%lld", board, rank, score]);
        }];
    }];
}

}

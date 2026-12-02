// Cash top-ups for Neon Getaway (round 10): optional consumable in-app purchases through Apple's StoreKit (the original
// Objective-C API: SKProductsRequest + SKPaymentQueue, which builds with the existing Unity/Xcode pipeline).
// Called from C# (Assets/Game/Store/NativeStore.cs) on the main thread; every call returns at once and StoreKit's answers
// go back with UnitySendMessage to the "NGStore" object (StoreRunner).
//
// OFF by default. The store code below is compiled only when the iOS post-process (Assets/Editor/NGPostBuild.cs) found the
// flag file Logs/enable_iap on the Mac: then it defines NG_STOREKIT=1 for UnityFramework, links StoreKit.framework and
// writes Info.plist NGStore = YES. Without the flag this file is the stub at the bottom: no StoreKit import, nothing
// linked, NGStoreAvailable() = 0, and the game never shows a price.
//
// Rules this file keeps (docs/IAP_SETUP.md): prices are StoreKit's own localized strings; Apple's own sheet confirms
// every purchase (Ask to Buy and Screen Time included); a transaction is finished only when the game says its credits
// are saved (NGStoreFinish), so unfinished ones are handed over again at the next launch; failed transactions carry
// nothing and are finished here at once. No receipts are sent anywhere, no servers of ours, no other networking.
#import <Foundation/Foundation.h>
#include "UnityInterface.h"   // UnitySendMessage

static NSString *NGStoreReceiver = @"NGStore";

static void NGStoreSend(NSString *method, NSString *msg) {
    NSString *m = [method copy], *s = [msg ?: @"" copy];
    dispatch_async(dispatch_get_main_queue(), ^{
        UnitySendMessage([NGStoreReceiver UTF8String], [m UTF8String], [s UTF8String]);
    });
}

static NSString *NGStoreClean(NSString *s) {
    if (s == nil) return @"";
    return [[s stringByReplacingOccurrencesOfString:@"\t" withString:@" "] stringByReplacingOccurrencesOfString:@"\n" withString:@" "];
}

#if defined(NG_STOREKIT) && NG_STOREKIT
#import <StoreKit/StoreKit.h>

@interface NGStoreObserver : NSObject <SKPaymentTransactionObserver, SKProductsRequestDelegate>
@property (nonatomic, strong) NSMutableDictionary<NSString *, SKProduct *> *products;
@property (nonatomic, strong) NSMutableDictionary<NSString *, SKPaymentTransaction *> *open;   // purchased, not finished
@property (nonatomic, strong) SKProductsRequest *request;
@end

@implementation NGStoreObserver
- (instancetype)init {
    if ((self = [super init])) { _products = [[NSMutableDictionary alloc] init]; _open = [[NSMutableDictionary alloc] init]; }
    return self;
}

- (void)productsRequest:(SKProductsRequest *)request didReceiveResponse:(SKProductsResponse *)response {
    NSMutableString *msg = [NSMutableString stringWithString:@"ok"];
    for (SKProduct *p in response.products) {
        self.products[p.productIdentifier] = p;
        NSNumberFormatter *f = [[NSNumberFormatter alloc] init];
        f.numberStyle = NSNumberFormatterCurrencyStyle;
        f.locale = p.priceLocale;
        NSString *price = [f stringFromNumber:p.price] ?: @"";
        [msg appendFormat:@"\nP\t%@\t%@\t%@", NGStoreClean(p.productIdentifier), NGStoreClean(price), NGStoreClean(p.localizedTitle)];
    }
    for (NSString *bad in response.invalidProductIdentifiers) [msg appendFormat:@"\nX\t%@", NGStoreClean(bad)];
    NGStoreSend(@"OnStoreProducts", msg);
}

- (void)request:(SKRequest *)request didFailWithError:(NSError *)error {
    NGStoreSend(@"OnStoreProducts", [NSString stringWithFormat:@"err\terror %ld", (long)error.code]);
}

- (void)requestDidFinish:(SKRequest *)request {
    if (request == self.request) self.request = nil;
}

// 0 purchasing, 1 purchased, 2 failed, 3 cancelled, 4 deferred, 5 restored (NativeStore.ReceiveTransaction).
- (void)send:(SKPaymentTransaction *)t state:(int)state {
    NSString *err = t.error != nil ? [NSString stringWithFormat:@"error %ld", (long)t.error.code] : @"";
    NGStoreSend(@"OnStoreTx", [NSString stringWithFormat:@"%d\t%@\t%@\t%@", state, NGStoreClean(t.transactionIdentifier),
                               NGStoreClean(t.payment.productIdentifier), err]);
}

- (void)paymentQueue:(SKPaymentQueue *)queue updatedTransactions:(NSArray<SKPaymentTransaction *> *)transactions {
    for (SKPaymentTransaction *t in transactions) {
        switch (t.transactionState) {
            case SKPaymentTransactionStatePurchasing:
                [self send:t state:0];
                break;
            case SKPaymentTransactionStatePurchased:
            case SKPaymentTransactionStateRestored:
                // Kept open until the game has saved the credits (NGStoreFinish).
                if (t.transactionIdentifier != nil) self.open[t.transactionIdentifier] = t;
                [self send:t state:t.transactionState == SKPaymentTransactionStatePurchased ? 1 : 5];
                break;
            case SKPaymentTransactionStateFailed: {
                BOOL cancelled = t.error != nil && [t.error.domain isEqualToString:SKErrorDomain] && t.error.code == SKErrorPaymentCancelled;
                [self send:t state:cancelled ? 3 : 2];
                [queue finishTransaction:t];   // nothing was bought: nothing to keep
                break;
            }
            case SKPaymentTransactionStateDeferred:
                [self send:t state:4];   // Ask to Buy: StoreKit calls again when a parent decides
                break;
        }
    }
}
@end

static NGStoreObserver *NGStoreObs = nil;

extern "C" {

int NGStoreAvailable(void) {
    id flag = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"NGStore"];
    return [flag respondsToSelector:@selector(boolValue)] && [flag boolValue] ? 1 : 0;
}

int NGStoreCanPay(void) { return NGStoreAvailable() && [SKPaymentQueue canMakePayments] ? 1 : 0; }

// Starts listening (once). StoreKit hands over every unfinished transaction from earlier launches right away.
void NGStoreStart(const char *receiver) {
    if (!NGStoreAvailable()) return;
    if (receiver != NULL) NGStoreReceiver = [NSString stringWithUTF8String:receiver];
    if (NGStoreObs != nil) return;
    NGStoreObs = [[NGStoreObserver alloc] init];
    [[SKPaymentQueue defaultQueue] addTransactionObserver:NGStoreObs];
}

// Product ids separated by newlines.
void NGStoreFetch(const char *idsJoined) {
    if (!NGStoreAvailable() || NGStoreObs == nil || idsJoined == NULL) return;
    NSArray *ids = [[NSString stringWithUTF8String:idsJoined] componentsSeparatedByString:@"\n"];
    SKProductsRequest *r = [[SKProductsRequest alloc] initWithProductIdentifiers:[NSSet setWithArray:ids]];
    r.delegate = NGStoreObs;
    NGStoreObs.request = r;   // kept alive until it finishes
    [r start];
}

// Apple's purchase sheet for one loaded product (its price, its confirmation).
void NGStoreBuy(const char *productId) {
    NSString *pid = productId != NULL ? [NSString stringWithUTF8String:productId] : @"";
    SKProduct *p = NGStoreObs != nil ? NGStoreObs.products[pid] : nil;
    if (!NGStoreAvailable() || p == nil || ![SKPaymentQueue canMakePayments]) {
        NGStoreSend(@"OnStoreTx", [NSString stringWithFormat:@"2\t\t%@\tnot available", NGStoreClean(pid)]);
        return;
    }
    [[SKPaymentQueue defaultQueue] addPayment:[SKPayment paymentWithProduct:p]];
}

// The game saved this transaction's credits: StoreKit may forget it now.
void NGStoreFinish(const char *transactionId) {
    if (NGStoreObs == nil || transactionId == NULL) return;
    NSString *tid = [NSString stringWithUTF8String:transactionId];
    SKPaymentTransaction *t = NGStoreObs.open[tid];
    if (t == nil) {
        for (SKPaymentTransaction *q in [SKPaymentQueue defaultQueue].transactions)
            if ([q.transactionIdentifier isEqualToString:tid]) { t = q; break; }
    }
    if (t == nil) return;
    [NGStoreObs.open removeObjectForKey:tid];
    [[SKPaymentQueue defaultQueue] finishTransaction:t];
}

// Hands every purchased-but-unfinished transaction over again (the game wasn't ready to save them before).
void NGStoreResend(void) {
    if (NGStoreObs == nil) return;
    for (SKPaymentTransaction *t in [SKPaymentQueue defaultQueue].transactions) {
        if (t.transactionState == SKPaymentTransactionStatePurchased || t.transactionState == SKPaymentTransactionStateRestored) {
            if (t.transactionIdentifier != nil) NGStoreObs.open[t.transactionIdentifier] = t;
            [NGStoreObs send:t state:t.transactionState == SKPaymentTransactionStatePurchased ? 1 : 5];
        }
    }
}

}

#else
// Purchases not built in (no Logs/enable_iap when this build was made): no StoreKit at all.
extern "C" {
int NGStoreAvailable(void) { return 0; }
int NGStoreCanPay(void) { return 0; }
void NGStoreStart(const char *receiver) { }
void NGStoreFetch(const char *idsJoined) { }
void NGStoreBuy(const char *productId) {
    NGStoreSend(@"OnStoreTx", [NSString stringWithFormat:@"2\t\t%@\tnot available", NGStoreClean(productId != NULL ? [NSString stringWithUTF8String:productId] : @"")]);
}
void NGStoreFinish(const char *transactionId) { }
void NGStoreResend(void) { }
}
#endif

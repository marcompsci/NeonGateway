// Reads and writes the Swift app's saves in NSUserDefaults (same bundle ID, so the same store).
// The Swift app kept JSON Data under "neon.progress.v1" and "neon.settings.v1".
#import <Foundation/Foundation.h>
#include <string.h>
#include <stdlib.h>

static char *NGCopy(NSString *s) {
    if (s == nil) return NULL;
    const char *u = [s UTF8String];
    char *out = (char *)malloc(strlen(u) + 1);   // Unity's marshaller frees it
    strcpy(out, u);
    return out;
}

extern "C" {
char *NGDefaultsReadData(const char *key) {
    NSString *k = [NSString stringWithUTF8String:key];
    id v = [[NSUserDefaults standardUserDefaults] objectForKey:k];
    if ([v isKindOfClass:[NSData class]]) {
        NSString *s = [[NSString alloc] initWithData:(NSData *)v encoding:NSUTF8StringEncoding];
        return NGCopy(s);
    }
    if ([v isKindOfClass:[NSString class]]) return NGCopy((NSString *)v);
    return NULL;
}

void NGDefaultsWriteData(const char *key, const char *json) {
    NSString *k = [NSString stringWithUTF8String:key];
    NSData *d = [[NSString stringWithUTF8String:json] dataUsingEncoding:NSUTF8StringEncoding];
    [[NSUserDefaults standardUserDefaults] setObject:d forKey:k];
}
}

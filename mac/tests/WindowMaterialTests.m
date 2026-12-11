#import "../EveOPreview.Mac/Native/WindowMaterial.m"
#include <assert.h>

int main(void) {
    @autoreleasepool {
        [NSApplication sharedApplication];
        NSWindow *window = [[NSWindow alloc] initWithContentRect:NSMakeRect(0, 0, 400, 300)
            styleMask:NSWindowStyleMaskTitled backing:NSBackingStoreBuffered defer:NO];
        assert(eop_apply_window_material(NULL, 1) == 0);
        int result = eop_apply_window_material((__bridge void *)window, 1);
        assert(result == (NSClassFromString(@"NSGlassEffectView") ? 2 : 1));
        EOPMaterialHost *host = objc_getAssociatedObject(window, &EOPMaterialKey);
        assert(host && host.material && [window.contentView.subviews containsObject:host]);
        NSUInteger count = window.contentView.subviews.count;
        assert(eop_apply_window_material((__bridge void *)window, 0) == result);
        assert([window.appearance.name isEqualToString:NSAppearanceNameAqua]);
        eop_apply_window_material((__bridge void *)window, 1);
        assert([window.appearance.name isEqualToString:NSAppearanceNameDarkAqua]);
        assert(window.contentView.subviews.count == count);
        [window setContentSize:NSMakeSize(500, 240)];
        assert(host.frame.size.width == 500 && host.frame.size.height == 240);
        assert(host.material.frame.size.width == 500);
        assert([host hitTest:NSMakePoint(10, 10)] == nil);
        [host accessibilityChanged:nil];
        assert(window.opaque == NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceTransparency);
        printf("PASS: native %s material, idempotence, resizing, click-through and accessibility fallback.\n",
            result == 2 ? "Liquid Glass" : "vibrancy");
    }
}

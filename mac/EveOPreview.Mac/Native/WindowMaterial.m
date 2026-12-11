#import <AppKit/AppKit.h>
#import <objc/runtime.h>

// A background sibling of Avalonia's rendering view, not an overlay over its controls.
@interface EOPMaterialHost : NSView
@property(nonatomic, strong) NSView *material;
- (void)accessibilityChanged:(NSNotification *)notification;
@end

@implementation EOPMaterialHost
- (NSView *)hitTest:(NSPoint)point { return nil; }
- (void)viewDidMoveToWindow {
    [super viewDidMoveToWindow];
    [NSWorkspace.sharedWorkspace.notificationCenter removeObserver:self];
    if (self.window) {
        [NSWorkspace.sharedWorkspace.notificationCenter addObserver:self
            selector:@selector(accessibilityChanged:)
            name:NSWorkspaceAccessibilityDisplayOptionsDidChangeNotification object:nil];
        [self accessibilityChanged:nil];
    }
}
- (void)accessibilityChanged:(NSNotification *)notification {
    if (!NSThread.isMainThread) {
        __weak EOPMaterialHost *weakSelf = self;
        dispatch_async(dispatch_get_main_queue(), ^{ [weakSelf accessibilityChanged:nil]; });
        return;
    }
    BOOL reduced = NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceTransparency;
    self.material.hidden = reduced;
    self.window.backgroundColor = reduced ? NSColor.windowBackgroundColor : NSColor.clearColor;
    self.window.opaque = reduced;
}
- (void)dealloc { [NSWorkspace.sharedWorkspace.notificationCenter removeObserver:self]; }
@end

static char EOPMaterialKey;

int eop_apply_window_material(void *handle, int dark) {
    if (!handle || !NSThread.isMainThread) return 0;
    NSWindow *window = (__bridge NSWindow *)handle;
    if (![window isKindOfClass:NSWindow.class] || !window.contentView) return 0;
    window.appearance = [NSAppearance appearanceNamed:dark ? NSAppearanceNameDarkAqua : NSAppearanceNameAqua];
    EOPMaterialHost *existing = objc_getAssociatedObject(window, &EOPMaterialKey);
    if (existing) return NSClassFromString(@"NSGlassEffectView") ? 2 : 1;
    NSView *container = window.contentView;
    EOPMaterialHost *host = [[EOPMaterialHost alloc] initWithFrame:container.bounds];
    host.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable;
    NSView *material;
    int result;
    Class glassClass = NSClassFromString(@"NSGlassEffectView");
    if (glassClass) {
        // Public properties via KVC also allow building against a pre-26 SDK.
        material = [[glassClass alloc] initWithFrame:host.bounds];
        [material setValue:@0 forKey:@"style"];
        [material setValue:@16 forKey:@"cornerRadius"];
        [material setValue:[[NSView alloc] initWithFrame:host.bounds] forKey:@"contentView"];
        result = 2;
    } else {
        NSVisualEffectView *vibrancy = [[NSVisualEffectView alloc] initWithFrame:host.bounds];
        vibrancy.material = NSVisualEffectMaterialUnderWindowBackground;
        vibrancy.blendingMode = NSVisualEffectBlendingModeBehindWindow;
        vibrancy.state = NSVisualEffectStateFollowsWindowActiveState;
        material = vibrancy;
        result = 1;
    }
    material.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable;
    host.material = material;
    [host addSubview:material];
    [container addSubview:host positioned:NSWindowBelow relativeTo:nil];
    objc_setAssociatedObject(window, &EOPMaterialKey, host, OBJC_ASSOCIATION_RETAIN_NONATOMIC);
    window.titlebarAppearsTransparent = YES;
    [host accessibilityChanged:nil];
    return result;
}

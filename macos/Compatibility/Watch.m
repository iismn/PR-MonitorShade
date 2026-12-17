#import "Detection.h"

// All state changes run on the main dispatch queue. Retry only after a quiet
// period, giving the Thunderbolt dock and WindowServer time to finish.
static dispatch_source_t timer, fallback;
static NSURL *tool;
static NSString *lastState;
static NSUInteger attempts;
static double nextAttempt;
static BOOL sleeping;
static void status(NSString *s) {
    if([s isEqual:lastState])return;
    lastState=[s copy];
    NSURL *dir=[NSFileManager.defaultManager URLsForDirectory:NSCachesDirectory inDomains:NSUserDomainMask].firstObject;
    NSString *line=[NSString stringWithFormat:@"%@ %@\n",NSDate.date,s];
    [line writeToURL:[dir URLByAppendingPathComponent:@"haus.grey.MonitorShade.compatibility.status"] atomically:YES encoding:NSUTF8StringEncoding error:nil];
}
static void after(double seconds) {
    dispatch_source_set_timer(timer,dispatch_time(DISPATCH_TIME_NOW,(int64_t)(seconds*NSEC_PER_SEC)),DISPATCH_TIME_FOREVER,200*NSEC_PER_MSEC);
}
static void reset(void) {attempts=0; nextAttempt=0;}
static void inspect(void) {
    @autoreleasepool {
        if(sleeping)return;
        if(!candidate()) {
            reset();
            status(online().count==2?@"dual-online":@"waiting-for-dock-or-displays");
            return;
        }
        double now=NSProcessInfo.processInfo.systemUptime;
        if(attempts>=3) {status(@"paused-until-reconnect");return;}
        if(now<nextAttempt){after(nextAttempt-now);return;}
        attempts++;
        status([NSString stringWithFormat:@"checking-connection-%lu",(unsigned long)attempts]);
        NSTask *task=[NSTask new];
        task.executableURL=tool;
        task.arguments=@[@"--auto"];
        NSError *error=nil;
        if([task launchAndReturnError:&error]) {
            // The helper re-checks the original EDID, both ports and pipe
            // ownership, then either returns immediately or restores the pair.
            [task waitUntilExit];
            status(task.terminationStatus==0?@"checked":@"retry-pending");
        } else status(@"could-not-start-helper");
        nextAttempt=NSProcessInfo.processInfo.systemUptime+(attempts==1?9:25);
        after(3);
    }
}
static void displayChanged(CGDirectDisplayID display, CGDisplayChangeSummaryFlags flags, void *ctx) {
    if(!(flags & kCGDisplayBeginConfigurationFlag)) dispatch_async(dispatch_get_main_queue(),^{after(3);});
}
static void ioChanged(void *ctx,io_iterator_t it) {
    io_service_t s;
    BOOL changed=NO;
    while((s=IOIteratorNext(it))) {IOObjectRelease(s);changed=YES;}
    if(changed){
        if(ctx) reset(); // Physical dock adapters appeared or disappeared.
        after(3);
    }
}
static IONotificationPortRef port;
static io_iterator_t iter[4];
static void registerHardware(void) {
    port=IONotificationPortCreate(kIOMainPortDefault);
    if(!port)return;
    IONotificationPortSetDispatchQueue(port,dispatch_get_main_queue());
    for(int i=0;i<4;++i) {
        const char *cls=i<2?"AppleThunderboltDPOutAdapterOS":"DCPAVServiceProxy";
        void *ctx=i<2?(void *)port:NULL;
        if(!IOServiceAddMatchingNotification(port,(i%2)?kIOTerminatedNotification:kIOFirstMatchNotification,
            IOServiceMatching(cls),ioChanged,ctx,&iter[i])) ioChanged(ctx,iter[i]);
    }
}
int main(int argc, const char **argv) {
    @autoreleasepool {
        NSString *exe=[NSString stringWithUTF8String:argv[0]];
        NSString *contents=exe.stringByDeletingLastPathComponent.stringByDeletingLastPathComponent;
        tool=[NSURL fileURLWithPath:[contents stringByAppendingPathComponent:@"Helpers/DisplayRepair"]];
        if(![NSFileManager.defaultManager isExecutableFileAtPath:tool.path])return 2;
        timer=dispatch_source_create(DISPATCH_SOURCE_TYPE_TIMER,0,0,dispatch_get_main_queue());
        dispatch_source_set_event_handler(timer,^{inspect();});
        dispatch_resume(timer);
        fallback=dispatch_source_create(DISPATCH_SOURCE_TYPE_TIMER,0,0,dispatch_get_main_queue());
        dispatch_source_set_timer(fallback,dispatch_time(DISPATCH_TIME_NOW,45*NSEC_PER_SEC),45*NSEC_PER_SEC,5*NSEC_PER_SEC);
        dispatch_source_set_event_handler(fallback,^{after(3);});
        dispatch_resume(fallback);
        CGError err=CGDisplayRegisterReconfigurationCallback(displayChanged,NULL);
        registerHardware();
        NSNotificationCenter *center=NSWorkspace.sharedWorkspace.notificationCenter;
        for(NSString *n in @[NSWorkspaceDidWakeNotification,NSWorkspaceScreensDidWakeNotification,NSWorkspaceSessionDidBecomeActiveNotification]) {
            [center addObserverForName:n object:nil queue:NSOperationQueue.mainQueue usingBlock:^(NSNotification *note){
                sleeping=NO; reset(); after(4);
            }];
        }
        for(NSString *n in @[NSWorkspaceWillSleepNotification,NSWorkspaceScreensDidSleepNotification,NSWorkspaceSessionDidResignActiveNotification]) {
            [center addObserverForName:n object:nil queue:NSOperationQueue.mainQueue usingBlock:^(NSNotification *note){
                sleeping=YES; status(@"sleeping-or-inactive");
            }];
        }
        status(err==kCGErrorSuccess && port?@"listening":@"using-fallback");
        after(3);
    }
    CFRunLoopRun();
    return 0;
}

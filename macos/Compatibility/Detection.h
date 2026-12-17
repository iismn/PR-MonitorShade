#pragma once
#import <Cocoa/Cocoa.h>
#import <IOKit/IOKitLib.h>
static NSArray *entries(const char *cls) {
    io_iterator_t it;
    if(IOServiceGetMatchingServices(kIOMainPortDefault, IOServiceMatching(cls), &it)) return @[];
    NSMutableArray *list=[NSMutableArray array];
    io_service_t obj;
    while ((obj=IOIteratorNext(it))) {
        [list addObject:@(obj)];
        // Keep the service alive until our caller finishes.
    }
    IOObjectRelease(it);
    return list;
}
static id prop(io_service_t o, NSString *k) {
    return CFBridgingRelease(IORegistryEntryCreateCFProperty(o, (__bridge CFStringRef)k, NULL, 0));
}
static BOOL dockReady(void) {
    BOOL razer=NO;
    int hpd=0;
    for (NSNumber *v in entries("IOUSBHostDevice")) {
        io_service_t s=v.unsignedIntValue;
        if ([prop(s,@"idVendor") intValue]==0x1532 && [prop(s,@"idProduct") intValue]==4654) razer=YES;
        IOObjectRelease(s);
    }
    if(!razer) return NO;
    for (NSNumber *v in entries("AppleThunderboltDPOutAdapterOS")) {
        io_service_t s=v.unsignedIntValue;
        if([prop(s,@"HPD State") boolValue]) ++hpd;
        IOObjectRelease(s);
    }
    return hpd==2;
}
static NSArray *online(void) {
    CGDirectDisplayID ds[12]; uint32_t n=0;
    NSMutableArray *a=[NSMutableArray array];
    if(CGGetOnlineDisplayList(12,ds,&n))return a;
    for(uint32_t i=0;i<n;i++) {
        CGDirectDisplayID d=ds[i];
        if(!CGDisplayIsBuiltin(d) && CGDisplayVendorNumber(d)==0x6b3 && CGDisplayModelNumber(d)==0xaa37)
            [a addObject:@(d)];
    }
    return a;
}

static BOOL candidate(void) {
    NSArray *ids=online();
    if(ids.count!=1)return NO;
    CGDirectDisplayID d=[ids[0] unsignedIntValue];
    return CGDisplayIsActive(d) && !CGDisplayIsAsleep(d) && dockReady();
}

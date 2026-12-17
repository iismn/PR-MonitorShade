#import <Cocoa/Cocoa.h>
#import <IOKit/IOKitLib.h>
#import <unistd.h>
#import <sys/file.h>

// Only use the external DCP's volatile EDID. Never write to monitor memory.
extern CFTypeRef IOAVServiceCreateWithService(CFAllocatorRef, io_service_t) __attribute__((weak_import));
extern IOReturn IOAVServiceCopyEDID(CFTypeRef, CFDataRef *) __attribute__((weak_import));
extern IOReturn IOAVServiceSetVirtualEDIDMode(CFTypeRef, uint32_t, CFDataRef) __attribute__((weak_import));
#import "Detection.h"
static BOOL good(NSData *ed) {
    if(ed.length!=384 && ed.length!=256)return NO;
    const unsigned char *p=ed.bytes;
    if(memcmp(p,"\x00\xff\xff\xff\xff\xff\xff\x00\x06\xb3\x37\xaa",12)||(p[126]+1)*128!=ed.length)return NO;
    for(int off=0;off<ed.length;off+=128) {
        uint8_t sum=0;
        for(int j=0;j<128;++j)sum+=p[off+j];
        if(sum)return NO;
    }
    return YES;
}
// Preserve this panel's identity and native 4K timing. Only accept the
// tested PG27UCWM layout with CTA VIC 118 and a 240 Hz DisplayID block.
// This data lives only in memory and is never flashed to the monitor.
static void checksum(uint8_t *block) {
    uint8_t total=0;
    for(unsigned i=0;i<127;i++)total+=block[i];
    block[127]=(uint8_t)(-total);
}
static NSData *limit120(NSData *ed) {
    if(!good(ed) || ed.length!=384)return nil;
    const uint8_t *p=ed.bytes;
    if(memcmp(p+95,"PG27UCWM",8) || p[54]!=0x4d || p[55]!=0xd0 ||
       p[75]!=0xfd || p[78]!=240 || p[128]!=2 || p[129]!=3 ||
       p[130]!=81 || p[256]!=0x70 || p[261]!=3 || p[263]!=80) return nil;
    NSMutableData *out=[NSMutableData dataWithLength:256];
    uint8_t *b=out.mutableBytes;
    memcpy(b,p,132);
    const uint8_t limits[]={8,48,120,30,30,120,1};
    memcpy(b+76,limits,sizeof(limits));
    b[126]=1;
    size_t end=128+p[130], dst=132;
    BOOL supports120=NO;
    for(size_t i=132;i<end;) {
        unsigned tag=p[i]>>5, len=p[i]&31;
        if(i+1+len>end)return nil;
        if(tag==2)for(unsigned j=1;j<=len;++j)if(p[i+j]==118)supports120=YES;
        // Remove the vendor block advertising a 240 Hz FreeSync range.
        if(!(tag==3 && len>=3 && p[i+1]==26 && !p[i+2] && !p[i+3])) {
            memcpy(b+dst,p+i,len+1);
            dst+=len+1;
        }
        i+=len+1;
    }
    if(!supports120)return nil;
    for(size_t j=end;j<255;j++)if(p[j])return nil;
    b[130]=(uint8_t)(dst-128);
    checksum(b); checksum(b+128);
    return good(out)?out:nil;
}
static NSArray *screens(void) {
    if(!IOAVServiceCreateWithService || !IOAVServiceCopyEDID || !IOAVServiceSetVirtualEDIDMode)return @[];
    NSMutableArray *out=[NSMutableArray array];
    for(NSNumber *v in entries("DCPAVServiceProxy")) {
        io_service_t s=v.unsignedIntValue;
        BOOL ext=[prop(s,@"Location") isEqual:@"External"];
        CFTypeRef av=ext?IOAVServiceCreateWithService(NULL,s):NULL;
        IOObjectRelease(s);
        if(!av)continue;
        CFDataRef d=NULL;
        IOReturn err=IOAVServiceCopyEDID(av,&d);
        NSData *ed=CFBridgingRelease(d);
        if(!err && good(ed)) {
            NSData *cap=limit120(ed);
            const uint8_t *bytes=ed.bytes;
            if(cap || (ed.length==256 && bytes[78]==120 && !memcmp(bytes+95,"PG27UCWM",8))) {
                NSData *identity=[ed subdataWithRange:NSMakeRange(113,12)];
                [out addObject:@{@"name":identity,@"service":(__bridge id)av,@"limited":@(!cap),@"cap":cap?:ed}];
            }
        }
        CFRelease(av);
    }
    return out;
}
static BOOL match(CGDisplayModeRef m, CGDirectDisplayID d) {
    if(!m)return NO;
    BOOL portrait = ((int)lround(CGDisplayRotation(d)) % 180)!=0;
    size_t w=portrait ? 1440 : 2560, h=portrait ? 2560 : 1440;
    return CGDisplayModeGetWidth(m)==w && CGDisplayModeGetHeight(m)==h &&
        CGDisplayModeGetPixelWidth(m)==2*w && CGDisplayModeGetPixelHeight(m)==2*h &&
        fabs(CGDisplayModeGetRefreshRate(m)-120)<0.25;
}
static BOOL configured(void) {
    NSArray *ids=online();
    if(ids.count!=2)return NO;
    for(NSNumber *item in ids) {
        CGDirectDisplayID d=item.unsignedIntValue;
        if(!CGDisplayIsActive(d)||CGDisplayIsInMirrorSet(d)||CGDisplayIsAsleep(d))return NO;
        CGDisplayModeRef m=CGDisplayCopyDisplayMode(d);
        BOOL ok=match(m,d);
        if(m)CGDisplayModeRelease(m);
        if(!ok)return NO;
    }
    return YES;
}
static BOOL setModes(void) {
    if(configured())return YES;
    NSArray *ids=online();
    if(ids.count!=2||screens().count!=2)return NO;
    CGDisplayConfigRef config=NULL;
    if(CGBeginDisplayConfiguration(&config))return NO;
    for(NSNumber *item in ids) {
        CGDirectDisplayID d=item.unsignedIntValue;
        NSArray *all=CFBridgingRelease(CGDisplayCopyAllDisplayModes(d,(__bridge CFDictionaryRef)@{(__bridge NSString *)kCGDisplayShowDuplicateLowResolutionModes:@YES}));
        BOOL ok=NO;
        for(id o in all) {
            CGDisplayModeRef m=(__bridge CGDisplayModeRef)o;
            if(!match(m,d))continue;
            if(CGDisplayMirrorsDisplay(d)!=kCGNullDirectDisplay && CGConfigureDisplayMirrorOfDisplay(config,d,kCGNullDirectDisplay))break;
            ok=CGConfigureDisplayWithDisplayMode(config,d,m,NULL)==kCGErrorSuccess;
            break;
        }
        if(!ok){ CGCancelDisplayConfiguration(config); return NO; }
    }
    if(CGCompleteDisplayConfiguration(config,kCGConfigurePermanently))return NO;
    sleep(2);
    return configured();
}
static BOOL applyCap(NSDictionary *target,BOOL on) {
    CFTypeRef av=(__bridge CFTypeRef)target[@"service"];
    CFDataRef data=on?(__bridge CFDataRef)target[@"cap"]:NULL;
    return IOAVServiceSetVirtualEDIDMode(av,on?1:0,data)==kIOReturnSuccess;
}
static BOOL eligible(NSArray *av) {
    if(av.count!=1||online().count!=1||[av[0][@"limited"] boolValue]||!dockReady())return NO;
    BOOL occupied=NO;
    for(NSNumber *v in entries("AppleDisplayConnectionManager")) {
        io_service_t s=v.unsignedIntValue;
        for(NSDictionary *p in prop(s,@"ConnectionMapping")) {
            if([p[@"ProductName"] isEqual:@"PG27UCWM"] && [p[@"PipeIDs"] count]==2)occupied=YES;
        }
        IOObjectRelease(s);
    }
    return occupied;
}
static NSString *restore(BOOL automatic) {
    if(automatic && !candidate())return nil;
    NSArray *av=screens();
    if(av.count==2 && configured())return nil;
    if(!dockReady())return @"Razer 독에 두 모니터의 연결 신호가 모두 들어오는지 확인해 주세요.";
    BOOL blocked=eligible(av);
    if(automatic && !blocked)return nil;
    if(blocked) {
        NSDictionary *target=av[0];
        if(!applyCap(target,YES))return @"Mac에서 임시 120Hz 설정을 적용하지 못했습니다.";
        for(int i=0;i<24;i++){
            usleep(500000);
            if(online().count==2 && screens().count==2)break;
        }
        sleep(2);
        av=screens();
        if(av.count!=2 || online().count!=2) {
            for(NSDictionary *item in av) if([item[@"name"] isEqual:target[@"name"]] && [item[@"limited"] boolValue])
                applyCap(item,NO);
            return @"두 번째 모니터가 응답하지 않았습니다. 모니터 전원과 DP 입력을 확인해 주세요.";
        }
    }
    if(av.count!=2 || online().count!=2)return @"저장된 두 PG27UCWM의 연결 상태가 예상과 다릅니다. 설정을 변경하지 않았습니다.";
    if(!setModes())return @"두 모니터를 감지했지만 2560 × 1440 HiDPI 및 120Hz 설정을 확인하지 못했습니다.";
    return nil;
}
int main(int argc,const char** argv) {
    @autoreleasepool {
        if(argc==2 && !strcmp(argv[1],"--check")) {
            NSArray *s=screens();
            printf("dock=%d known=%zu online=%zu eligible=%d configured=%d\n",dockReady(),(size_t)s.count,(size_t)online().count,eligible(s),configured());
            return !(s.count==2 && configured());
        }
        if(argc!=2 || strcmp(argv[1],"--auto"))return 2;
        NSString *lock=[NSTemporaryDirectory() stringByAppendingPathComponent:@"local.pg27-dual.restore.lock"];
        int fd=open(lock.fileSystemRepresentation,O_CREAT|O_RDWR|O_CLOEXEC|O_NOFOLLOW,0600);
        if(fd<0 || flock(fd,LOCK_EX|LOCK_NB)!=0)return 2;
        NSString *err=restore(YES);
        close(fd);
        if(err)fprintf(stderr,"%s\n",err.UTF8String);
        return err!=nil;
    }
}

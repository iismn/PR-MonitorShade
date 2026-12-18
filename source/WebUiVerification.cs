using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace MonitorShade
{
    internal static class WebUiVerification
    {
        internal static int Run(string path)
        {
            var report = new List<string>(); int result = 1;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var form = new SettingsForm(true, false);
            form.Loaded += async delegate {
                try {
                    for (int i = 0; i < 160 && !form.BrowserUi.Ready && form.BrowserUi.Error == null; i++) await Task.Delay(100);
                    if (!form.BrowserUi.Ready) throw new Exception("Chromium initialization failed: " + form.BrowserUi.Error);
                    var core = form.BrowserUi.Core;
                    report.Add("INFO: WebView2 " + core.Environment.BrowserVersionString);
                    report.Add("INFO: DPI " + System.Windows.PresentationSource.FromVisual(form).CompositionTarget.TransformToDevice.M11 * 96);
                    Func<string, string, Task> check = async (expression, name) => {
                        string actual = "false";
                        for (int attempt = 0; attempt < 20; attempt++) {
                            actual = await core.ExecuteScriptAsync("Boolean(" + expression + ")");
                            if (actual == "true") break;
                            await Task.Delay(100);
                        }
                        if (actual != "true") {
                            report.Add("INFO: UI state " + await core.ExecuteScriptAsync("JSON.stringify({error:window.monitorShadeError,master:monitorShadeState.master,monitors:monitorShadeState.monitors.map(m=>m.percent),dot:document.querySelector('#dotBrightness').dataset.value,number:document.querySelector('#masterPercent')._value,target:document.querySelector('#masterPercent')._target})"));
                            if (name.Contains("translation")) report.Add("INFO: Untranslated text " + await core.ExecuteScriptAsync("JSON.stringify([...document.querySelectorAll('p,label,h1,h2,summary,button,.sub-label,.monitor-model')].filter(n=>/[가-힣]/.test(n.textContent)).map(n=>n.textContent))"));
                            throw new Exception("FAIL: " + name + " => " + actual);
                        }
                        report.Add("PASS: " + name);
                    };
                    await core.ExecuteScriptAsync("document.fonts.ready.then(()=>window.fontsReady=true)");
                    await Task.Delay(800);
                    await check("!window.monitorShadeError && !!window.monitorShadeState", "Local Chromium UI loads without JavaScript errors");
                    await check("document.fonts.check('16px Pretendard', '한글 획 두께') && document.fonts.check('600 16px Pretendard', '함께 조절')", "Embedded Pretendard Regular and SemiBold load");
                    await check("getComputedStyle(document.body).fontFamily.includes('Pretendard')", "1.15.1 Pretendard face is restored");
                    await check("getComputedStyle(document.querySelector('.sync-row label')).fontWeight==='400' && getComputedStyle(document.querySelector('.monitor-name')).fontWeight==='600'", "Body and heading use distinct real Regular/SemiBold weights");
                    await check("[...document.fonts].filter(f=>f.family==='Pretendard').every(f=>f.status==='loaded')", "Both Pretendard faces are downloaded from embedded resources");
                    if (!core.Settings.IsNonClientRegionSupportEnabled) throw new Exception("Native draggable regions disabled");
                    report.Add("PASS: Chromium native caption dragging/double-click support is enabled");
                    WebLiveVerification.CheckResizeEdges(form, report, false);
                    await check("document.querySelectorAll('.monitor-card').length===2", "Two preview monitors are rendered");
                    await check("document.querySelectorAll('.device-art svg').length===2 && document.querySelector('.device-art[data-kind=portrait]') && document.querySelector('.device-art[data-kind=monitor]')", "Each card renders its display orientation");
                    await check("document.querySelector('main').scrollHeight<=document.querySelector('main').clientHeight+1", "All brightness controls fit inside the available window");
                    double previousWidth = form.Width, previousHeight = form.Height;
                    form.Width = form.MinWidth; form.Height = form.MinHeight;
                    form.PreviewDiscovery(4);
                    await check("document.querySelectorAll('.monitor-card').length===1 && document.querySelector('.device-art[data-kind=notebook] svg')", "A built-in Windows display shows a notebook");
                    await check("document.querySelector('.stepper').getBoundingClientRect().bottom<=innerHeight && document.querySelector('.monitor-card .range-wrap').getBoundingClientRect().bottom<=innerHeight", "No clipping at minimum size");
                    form.Width = previousWidth; form.Height = previousHeight;
                    form.PreviewDiscovery(0);
                    await check("document.querySelectorAll('.monitor-card').length===1 && document.querySelector('.device-art[data-kind=monitor]')", "Disconnect removes the old brightness card without reopening settings");
                    form.PreviewDiscovery(1);
                    await check("document.querySelectorAll('.monitor-card').length===2 && document.querySelector('.monitor-card input[type=range]').disabled && document.querySelector('.monitor-card input[type=checkbox]').disabled", "A new unsupported monitor appears with both brightness controls disabled");
                    await check("document.querySelector('.monitor-card .ddc-label').textContent.includes('사용 불가') && document.querySelector('.monitor-card .monitor-percent').hidden && document.querySelector('.monitor-card .monitor-error').textContent.includes('미지원')", "Unavailable DDC is explained without displaying a false zero-percent reading");
                    await check("document.querySelector('.monitor-card .monitor-model').textContent.includes('External display') && !document.querySelectorAll('.monitor-card input[type=range]')[1].disabled", "New left-hand monitor is ordered correctly while the other monitor remains adjustable");
                    using (var output = File.Create(path + ".ddc-unavailable.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    form.PreviewDiscovery(2);
                    await check("[...document.querySelectorAll('.monitor-card input[type=range]')].every(s=>!s.disabled) && document.querySelector('.monitor-card .monitor-percent').hidden===false", "A delayed DDC response enables brightness without a manual refresh");
                    form.PreviewDiscovery(3);
                    await check("document.querySelectorAll('.nav').length===6", "All six settings pages are available");
                    await check("!!document.querySelector('#WatchEnabled.switch') && !document.querySelector('[data-button=Start]')", "Automatic monitoring toggle replaces the Start button");
                    await core.ExecuteScriptAsync("document.querySelector('#WatchEnabled').checked=false;document.querySelector('#WatchEnabled').dispatchEvent(new Event('change'))");
                    await check("monitorShadeState.fields.WatchEnabled===false", "Automatic monitoring toggle reaches the native controller");
                    await core.ExecuteScriptAsync("document.querySelector('#WatchEnabled').checked=true;document.querySelector('#WatchEnabled').dispatchEvent(new Event('change'))");
                    await check("monitorShadeState.fields.WatchEnabled===true", "Monitoring can be re-enabled without leaving settings");
                    await form.VerifyAutoProtection((ok, message) => { if (!ok) throw new Exception("FAIL: " + message); report.Add("PASS: " + message); });
                    form.VerifyIdleFeature((ok, message) => { if (!ok) throw new Exception("FAIL: " + message); report.Add("PASS: " + message); });
                    await check("!!document.querySelector('#Protection #IdleDimEnabled') && monitorShadeState.fields.IdleDimSeconds==='60'", "Idle dimming is configured in OLED Protection with a 60-second default");
                    await core.ExecuteScriptAsync("document.querySelector('#IdleDimEnabled').click();document.querySelector('#IdleDimSeconds').value='23';document.querySelector('#IdleDimSeconds').dispatchEvent(new Event('change'))");
                    await check("monitorShadeState.fields.IdleDimEnabled && monitorShadeState.fields.IdleDimSeconds==='23'", "Idle dimming toggle and delay reach the native settings controller");
                    await check("document.querySelector('#Protection #IdleDimPercent').value==='10'", "Idle brightness defaults to 10 percent");
                    await core.ExecuteScriptAsync("document.querySelector('#IdleDimPercent').value='101';document.querySelector('#IdleDimPercent').dispatchEvent(new Event('change'))");
                    await check("document.querySelector('[data-message=IdleDimStatus]').textContent.includes('0~100')", "Invalid brightness leaves a validation message");
                    await core.ExecuteScriptAsync("document.querySelector('#IdleDimPercent').value='0';document.querySelector('#IdleDimPercent').dispatchEvent(new Event('change'))");
                    await check("monitorShadeState.fields.IdleDimPercent==='0' && !document.querySelector('[data-message=IdleDimStatus]').textContent", "Zero is accepted for blackout mode");
                    await core.ExecuteScriptAsync("document.querySelector('#IdleDimPercent').value='35';document.querySelector('#IdleDimPercent').dispatchEvent(new Event('change'))");
                    await check("monitorShadeState.fields.IdleDimPercent==='35'", "Custom percentage crosses the WebView bridge");
                    await core.ExecuteScriptAsync("document.querySelector('#IdleDimSeconds').value='0';document.querySelector('#IdleDimSeconds').dispatchEvent(new Event('change'))");
                    await check("document.querySelector('[data-message=IdleDimStatus]').textContent.includes('1~86400')", "Invalid idle timeout is explained without applying it");
                    await core.ExecuteScriptAsync("document.querySelector('#IdleDimEnabled').click()");
                    await check("!monitorShadeState.fields.IdleDimEnabled && !document.querySelector('[data-message=IdleDimStatus]').textContent", "Dimming can be disabled even with an invalid timeout draft");
                    await core.ExecuteScriptAsync("document.querySelector('#IdleDimSeconds').value='60';document.querySelector('#IdleDimSeconds').dispatchEvent(new Event('change'))");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Protection')"); await Task.Delay(350);
                    await core.ExecuteScriptAsync("document.querySelector('#IdleDimEnabled').closest('.card').scrollIntoView({block:'center'});document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
                    using (var output = File.Create(path + ".idle-dimming.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Brightness')"); await Task.Delay(350);
                    await core.ExecuteScriptAsync("document.querySelector('#masterRange').value=65;document.querySelector('#masterRange').dispatchEvent(new Event('input',{bubbles:true}))");
                    await Task.Delay(350);
                    await check("monitorShadeState.monitors.every(m=>m.percent===65)", "Chromium slider reaches the existing brightness controller and syncs absolute values");
                    await core.ExecuteScriptAsync("document.querySelector('[data-button=MasterPlus]').click()");
                    await Task.Delay(350);
                    await check("monitorShadeState.monitors.every(m=>m.percent===70)", "Plus button uses the existing synchronized step logic");
                    await check("document.querySelector('#dotBrightness').dataset.value==='70' && document.querySelectorAll('#dotBrightness circle').length>40", "Ambient card renders the real brightness as scalable dot glyphs");
                    await core.ExecuteScriptAsync("window.originalRequestAnimationFrame=window.requestAnimationFrame;window.requestAnimationFrame=callback=>originalRequestAnimationFrame(now=>callback(now-80))");
                    foreach (int percent in new[] { 0, 100, 70 }) {
                        await core.ExecuteScriptAsync("document.querySelector('#masterRange').value=" + percent + ";document.querySelector('#masterRange').dispatchEvent(new Event('input',{bubbles:true}))"); await Task.Delay(400);
                        await check("document.querySelector('#dotBrightness').dataset.value==='" + percent + "' && monitorShadeState.monitors.every(m=>m.percent===" + percent + ")", "Dot readout stays synchronized at " + percent + " percent");
                    }
                    await core.ExecuteScriptAsync("window.requestAnimationFrame=window.originalRequestAnimationFrame");
                    await check("!window.monitorShadeError", "A frame timestamp before the input event never produces an invalid dot glyph");
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').value='Backspace';document.querySelector('#settingsSearch').dispatchEvent(new Event('input'))");
                    await check("document.querySelectorAll('.search-result').length===1 && document.querySelector('.search-result').textContent.includes('창 크기 조절')", "Search finds resize shortcut by its key name");
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}))"); await Task.Delay(500);
                    await check("!document.querySelector('#Layout').hidden && document.activeElement.id==='resizeFeature' && !document.querySelector('#navigation').hidden", "Search Enter navigates and focuses the matching setting");
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').value='프리텐다드';document.querySelector('#settingsSearch').dispatchEvent(new Event('input'))");
                    await check("document.querySelectorAll('.search-result').length===1 && document.querySelector('.search-result').textContent.includes('글꼴')", "Korean search aliases find the font setting");
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').value='no-match-987';document.querySelector('#settingsSearch').dispatchEvent(new Event('input'))");
                    await check("document.querySelectorAll('.search-result').length===0 && !!document.querySelector('.search-empty')", "Empty search results are explained");
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}))");
                    await check("document.querySelector('#settingsSearch').value==='' && !document.querySelector('#navigation').hidden", "Escape restores the complete navigation");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Shortcuts')"); await Task.Delay(450);
                    await check("!document.querySelector('#Shortcuts').hidden && getComputedStyle(document.querySelector('#Shortcuts')).opacity==='1'", "Page fade ends at full opacity");
                    await check("document.querySelector('#Shortcuts #WindowsBrightnessEnabled').checked", "Windows brightness link is enabled by default");
                    await core.ExecuteScriptAsync("document.querySelector('#WindowsBrightnessEnabled').click();document.querySelector('[data-button=ApplyBrightness]').click()");
                    await check("!monitorShadeState.fields.WindowsBrightnessEnabled && monitorShadeState.fields.BrightnessHotkeys", "Windows brightness is independent from custom shortcuts");
                    await core.ExecuteScriptAsync("document.querySelector('#WindowsBrightnessEnabled').click();document.querySelector('[data-button=ApplyBrightness]').click()");
                    await check("monitorShadeState.fields.WindowsBrightnessEnabled", "Windows brightness integration can be turned back on");
                    await core.ExecuteScriptAsync("document.querySelector('#BrightnessStep').value='7';document.querySelector('#BrightnessStep').dispatchEvent(new Event('change'));document.querySelector('[data-button=ApplyBrightness]').click()"); await Task.Delay(350);
                    await check("monitorShadeState.fields.BrightnessStep==='7'", "Shortcut editor updates the native settings controller");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('General')"); await Task.Delay(400);
                    await core.ExecuteScriptAsync("document.querySelector('#AppearanceMode').value='1';document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))"); await Task.Delay(350);
                    await check("monitorShadeState.palette.light && monitorShadeState.fields.AppearanceMode.value===1", "Morning palette is warm and light");
                    await check("monitorShadeState.masterWarmth===0 && Number(getComputedStyle(document.querySelector('.ambient-master'),'::after').opacity)<.01", "Morning selection restores the green brightness card");
                    await core.ExecuteScriptAsync("document.querySelector('#UseBackdrop').click()"); await Task.Delay(350);
                    await check("document.body.classList.contains('solid') && !monitorShadeState.glass", "Blur can be disabled without a capture window");
                    await core.ExecuteScriptAsync("document.querySelector('#UseBackdrop').click();document.querySelector('#AppearanceMode').value='3';document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))"); await Task.Delay(350);
                    await check("monitorShadeState.fields.UseBackdrop && !monitorShadeState.palette.light", "Blur preference and evening palette restore");
                    await check("monitorShadeState.masterWarmth===1 && Number(getComputedStyle(document.querySelector('.ambient-master'),'::after').opacity)>.99", "Evening selection crossfades the brightness card to orange and pink");
                    await check("getComputedStyle(document.querySelector('#dotBrightness')).filter.includes('drop-shadow') && getComputedStyle(document.querySelector('.master-heading')).color!== 'rgb(37, 69, 50)'", "Dot glow and heading tint follow the warm card");
                    foreach (string page in new[] { "Protection", "Layout", "Shortcuts", "Help", "General", "Brightness" }) {
                        await core.ExecuteScriptAsync("monitorShadeNavigate('" + page + "')"); await Task.Delay(400);
                        await check("!document.querySelector('#" + page + "').hidden && !window.monitorShadeError", page + " page renders");
                        await check("document.querySelector('#main').scrollWidth<=document.querySelector('#main').clientWidth+1", page + " page fits without horizontal clipping");
                        if (page == "Protection") using (var image = File.Create(path + ".protection.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
                        if (page == "Layout") {
                            await check("document.querySelector('.scale-feature').textContent.includes('Backspace') && document.querySelector('.scale-feature').textContent.includes('70%')", "Monitor-ratio resize cycle is discoverable on the layout page");
                        }
                        if (page == "Shortcuts") {
                            await check("document.querySelector('#Shortcuts #layoutShortcutEditor') && document.querySelector('#Shortcuts #LayoutEnabled') && !document.querySelector('#Layout #layoutShortcutEditor')", "Window shortcut editor and enable switch live only in Shortcuts");
                            await core.ExecuteScriptAsync("document.querySelector('#LayoutEnabled').click();document.querySelector('[data-button=ApplyLayout]').click()"); await Task.Delay(300);
                            await check("!monitorShadeState.fields.LayoutEnabled && monitorShadeState.messages.LayoutStatus==='저장됨'", "Layout toggle applies to arrangement and resize shortcuts");
                            await core.ExecuteScriptAsync("document.querySelector('#LayoutEnabled').click();document.querySelector('[data-button=ApplyLayout]').click()"); await Task.Delay(300);
                        }
                    }
                    await core.ExecuteScriptAsync("monitorShadeNavigate('General');monitorShadeNavigate('Layout');monitorShadeNavigate('Brightness')"); await Task.Delay(500);
                    await check("document.querySelectorAll('.page:not([hidden])').length===1 && document.querySelectorAll('[aria-current=page]').length===1 && !document.querySelector('#Brightness').hidden", "Rapid navigation reaches the last requested page with no stale fade");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('General')"); await Task.Delay(350);
                    await core.ExecuteScriptAsync("document.querySelector('#Language').focus();document.querySelector('#Language').value='1';document.querySelector('#Language').dispatchEvent(new Event('change'))"); await Task.Delay(400);
                    await check("monitorShadeState.language==='EN' && document.documentElement.lang==='en' && document.querySelector('#GeneralTitle').textContent==='General'", "KO/EN selection changes the live UI without restarting");
                    await check("document.activeElement.id==='Language' && document.querySelector('#Language').value==='1'", "Focused language selector keeps EN selected while its options are translated");
                    await check("document.querySelector('.sync-row label').textContent==='Brightness sync' && document.querySelector('#settingsSearch').placeholder==='Search settings'", "Brightness sync label and search placeholder use English");
                    await check("document.querySelector('#AppearanceMode').options[1].text==='Morning · 09:00' && document.querySelector('[data-caption=close]').getAttribute('aria-label')==='Close'", "Dynamic options and accessibility names use English");
                    await check("[...document.querySelectorAll('.page,nav,aside')].every(e=>![...e.querySelectorAll('p,label,h1,h2,summary,button,.sub-label,.monitor-model')].some(n=>/[가-힣]/.test(n.textContent)))", "Every settings page and help paragraph has an English translation");
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').value='language';document.querySelector('#settingsSearch').dispatchEvent(new Event('input'))");
                    await check("document.querySelector('.search-result').textContent.includes('Language')", "English search finds the language setting");
                    await core.ExecuteScriptAsync("document.querySelector('#clearSearch').click();monitorShadeNavigate('Shortcuts')"); await Task.Delay(400);
                    await check("document.querySelectorAll('.layout-shortcut-row').length===6", "All six placement and resize actions have separate editors");
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').value='layout shortcuts';document.querySelector('#settingsSearch').dispatchEvent(new Event('input'))");
                    await check("document.querySelectorAll('.search-result').length===1 && document.querySelector('.search-result small').textContent==='Shortcuts'", "Search points window shortcut settings to the unified Shortcuts page");
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}))"); await Task.Delay(350);
                    await check("!document.querySelector('#Shortcuts').hidden && document.activeElement.id==='layoutShortcutEditor'", "Search opens and focuses the moved editor");
                    await core.ExecuteScriptAsync("document.querySelector('#layoutModifiersScale').value='6';document.querySelector('#layoutKeyScale').value='82';document.querySelector('#layoutKeyScale').dispatchEvent(new Event('change'))"); await Task.Delay(300);
                    await check("monitorShadeState.layoutShortcuts.find(b=>b.action==='Scale').key===82 && monitorShadeState.appliedShortcuts.find(b=>b.action==='Scale').key===8", "Editing a custom Ctrl+Shift+R resize chord does not activate it before Apply");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Layout')"); await Task.Delay(350);
                    await core.ExecuteScriptAsync("document.querySelector('#CenterPercent').value='80';document.querySelector('#CenterPercent').dispatchEvent(new Event('change'));document.querySelector('[data-button=ApplyCenter]').click()"); await Task.Delay(300);
                    await check("monitorShadeState.appliedCenterPercent===80 && monitorShadeState.appliedShortcuts.find(b=>b.action==='Scale').key===8", "Saving center size does not apply an unsaved shortcut draft");
                    await core.ExecuteScriptAsync("document.querySelector('#CenterPercent').value='101';document.querySelector('#CenterPercent').dispatchEvent(new Event('change'))"); await Task.Delay(300);
                    await check("document.querySelector('[data-button=ApplyCenter]').disabled && !document.querySelector('[data-button=ApplyLayout]').disabled", "Invalid center width blocks only the layout size save");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Shortcuts')"); await Task.Delay(350);
                    await core.ExecuteScriptAsync("document.querySelector('[data-button=ApplyLayout]').click()"); await Task.Delay(300);
                    await check("monitorShadeState.appliedShortcuts.find(b=>b.action==='Scale').key===82 && document.querySelector('#scaleKeys').textContent==='Ctrl + Shift + R' && document.querySelector('[data-message=LayoutStatus]').textContent==='Saved'", "Apply activates the custom chord and updates the displayed shortcut");
                    await check("monitorShadeState.appliedCenterPercent===80 && monitorShadeState.fields.CenterPercent==='101'", "Saving shortcuts preserves the last saved center width despite an invalid draft on another page");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Layout')"); await Task.Delay(350);
                    await core.ExecuteScriptAsync("document.querySelector('#CenterPercent').value='65';document.querySelector('#CenterPercent').dispatchEvent(new Event('change'));document.querySelector('[data-button=ApplyCenter]').click()"); await Task.Delay(300);
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Shortcuts')"); await Task.Delay(350);
                    await core.ExecuteScriptAsync("document.querySelector('#layoutModifiersCenter').value='6';document.querySelector('#layoutKeyCenter').value='82';document.querySelector('#layoutKeyCenter').dispatchEvent(new Event('change'));document.querySelector('[data-button=ApplyLayout]').click()"); await Task.Delay(300);
                    await check("monitorShadeState.appliedShortcuts.find(b=>b.action==='Center').key===46 && document.querySelector('[data-message=LayoutStatus]').textContent.includes('same shortcut')", "Duplicate chord is rejected without changing active shortcuts");
                    await core.ExecuteScriptAsync("document.querySelector('#resetLayoutShortcuts').click();document.querySelector('#layoutModifiersScale').value='1';document.querySelector('#layoutKeyScale').value='113';document.querySelector('#layoutKeyScale').dispatchEvent(new Event('change'));document.querySelector('[data-button=ApplyLayout]').click()"); await Task.Delay(300);
                    await check("document.querySelector('[data-message=LayoutStatus]').textContent.includes('brightness shortcut') && monitorShadeState.appliedShortcuts.find(b=>b.action==='Scale').key===82", "Layout editor rejects overlap with enabled brightness shortcuts");
                    await core.ExecuteScriptAsync("document.querySelector('#layoutModifiersScale').value='6';document.querySelector('#layoutKeyScale').value='115';document.querySelector('#layoutKeyScale').dispatchEvent(new Event('change'));document.querySelector('[data-button=ApplyLayout]').click()"); await Task.Delay(300);
                    await core.ExecuteScriptAsync("document.querySelector('#BrightnessModifier').value='3';document.querySelector('#BrightnessModifier').dispatchEvent(new Event('change'));document.querySelector('#BrightnessDown').value='3';document.querySelector('#BrightnessDown').dispatchEvent(new Event('change'));document.querySelector('[data-button=ApplyBrightness]').click()"); await Task.Delay(300);
                    await check("document.querySelector('[data-message=ShortcutsStatus]').textContent.includes('brightness shortcut') && monitorShadeState.appliedShortcuts.find(b=>b.action==='Scale').key===115", "Brightness editor also rejects overlap with an active layout shortcut");
                    await core.ExecuteScriptAsync("document.querySelector('#BrightnessModifier').value='0';document.querySelector('#BrightnessModifier').dispatchEvent(new Event('change'));document.querySelector('#BrightnessDown').value='1';document.querySelector('#BrightnessDown').dispatchEvent(new Event('change'));document.querySelector('[data-button=ApplyBrightness]').click()"); await Task.Delay(300);
                    await core.ExecuteScriptAsync("document.querySelector('#resetLayoutShortcuts').click();document.querySelector('[data-button=ApplyLayout]').click()"); await Task.Delay(300);
                    await check("monitorShadeState.appliedShortcuts.find(b=>b.action==='Scale').key===8 && monitorShadeState.appliedShortcuts.every(b=>b.modifiers===8)", "Default button restores original bindings when applied");
                    form.Width=960; form.Height=640; await Task.Delay(300);
                    await check("document.querySelector('#main').scrollWidth<=document.querySelector('#main').clientWidth+1 && [...document.querySelectorAll('.layout-shortcut-row select')].every(e=>e.getBoundingClientRect().right<=document.querySelector('#main').getBoundingClientRect().right)", "English shortcut editor fits the minimum window size");
                    form.Width=1120;form.Height=840; await Task.Delay(400);
                    await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Layout')"); await Task.Delay(350);
                    using (var output = File.Create(path + ".english-layout.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Shortcuts')"); await Task.Delay(350);
                    await core.ExecuteScriptAsync("document.querySelector('#layoutShortcutEditor').scrollIntoView({block:'center'});document.activeElement.blur()"); await Task.Delay(200);
                    using (var output = File.Create(path + ".english-shortcuts.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await core.ExecuteScriptAsync("monitorShadeNavigate('General')"); await Task.Delay(350);
                    using (var output = File.Create(path + ".english-general.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await core.ExecuteScriptAsync("document.querySelector('#Language').value='0';document.querySelector('#Language').dispatchEvent(new Event('change'))"); await Task.Delay(300);
                    await check("document.documentElement.lang==='ko' && document.querySelector('.sync-row label').textContent==='밝기 동기화' && document.querySelector('#GeneralTitle').textContent==='일반'", "Switching back restores Korean labels and the shortened sync label");
                    // Command validation is checked at the native boundary, not only in HTML.
                    foreach (var command in new[] {
                        new Dictionary<string, object> { { "action", "layoutShortcut" }, { "name", "Scale" }, { "modifiers", 0 }, { "key", 65 } },
                        new Dictionary<string, object> { { "action", "layoutShortcut" }, { "name", "Unknown" }, { "modifiers", 8 }, { "key", 65 } },
                        new Dictionary<string, object> { { "action", "field" }, { "name", "Language" }, { "value", 2 } },
                        new Dictionary<string, object> { { "action", "field" }, { "name", "Unknown" }, { "value", true } },
                        new Dictionary<string, object> { { "action", "brightness" }, { "id", "master" }, { "value", 101 } },
                        new Dictionary<string, object> { { "action", "field" }, { "name", "AppearanceMode" }, { "value", -1 } },
                        new Dictionary<string, object> { { "action", "button" }, { "name", "ArbitraryCommand" } }
                    }) {
                        bool rejected = false; try { form.WebCommand(command); } catch (ArgumentException) { rejected = true; }
                        if (!rejected) throw new Exception("FAIL: Invalid bridge command was accepted");
                    }
                    report.Add("PASS: Native bridge rejects unknown commands and invalid brightness/selection values");
                    await check("getComputedStyle(document.querySelector('.card')).borderRadius==='20px'", "20px translucent card geometry is preserved");
                    await check("getComputedStyle(document.querySelector('.card')).backgroundColor.startsWith('rgba')", "Cards remain translucent");
                    form.Width = 960; form.Height = 640; await Task.Delay(350);
                    await check("document.documentElement.scrollWidth===document.documentElement.clientWidth && document.querySelector('#main').scrollWidth<=document.querySelector('#main').clientWidth+1", "Minimum window size remains usable");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Layout')"); await Task.Delay(400);
                    await check("document.querySelector('#main').scrollWidth<=document.querySelector('#main').clientWidth+1 && [...document.querySelectorAll('.keycap')].every(e=>e.scrollWidth<=e.clientWidth+1)", "New layout cards and key labels fit the minimum window size");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Brightness')");
                    form.Width = 1120; form.Height = 840; await Task.Delay(400);
                    // Documentation previews use mock monitors and a solid base beneath
                    // the translucent UI; native Acrylic is verified separately.
                    await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
                    using (var output = File.Create(path + ".png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    report.Add("PASS: Chromium screenshot saved (native DWM backdrop is outside the web capture)");
                    await core.ExecuteScriptAsync("document.querySelector('#AppearanceMode').value='1';document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))"); await Task.Delay(1500);
                    await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
                    using (var output = File.Create(path + ".morning.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await core.ExecuteScriptAsync("document.querySelector('#AppearanceMode').value='4';document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))"); await Task.Delay(1500);
                    await check("monitorShadeState.masterWarmth===1 && Number(getComputedStyle(document.querySelector('.ambient-master'),'::after').opacity)>.99", "Night theme keeps the warm card on the midnight app background");
                    await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
                    using (var output = File.Create(path + ".night.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await core.ExecuteScriptAsync("document.querySelector('#AppearanceMode').value='1';document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))"); await Task.Delay(1500);
                    await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Layout')"); await Task.Delay(450);
                    await core.ExecuteScriptAsync("document.activeElement.blur()");
                    using (var output = File.Create(path + ".layout.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await VerifySidebar(core, path, check);
                    report.Add("INFO: No DDC writes, hotkey registrations or preferences changes in preview mode");
                    result = 0;
                } catch (Exception e) { report.Add(e.ToString()); }
                finally { File.WriteAllLines(path, report); form.AllowSystemExit(); form.Close(); app.Shutdown(); }
            };
            form.Show(); app.Run(); return result;
        }

        private static async Task VerifySidebar(CoreWebView2 core, string path, Func<string, string, Task> check)
        {
            // Chromium input only: no physical cursor movement or hardware monitor changes.
            Func<string, bool, Task> pointer = async (selector, click) => {
                string json = new JavaScriptSerializer().Deserialize<string>(await core.ExecuteScriptAsync(
                    "(()=>{const r=document.querySelector('" + selector + "').getBoundingClientRect();return JSON.stringify({type:'mouseMoved',x:r.right-16,y:r.top+12})})()"));
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", json);
                if (click) {
                    await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", json.Replace("mouseMoved", "mousePressed").Replace("}", ",\"button\":\"left\",\"clickCount\":1}"));
                    await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", json.Replace("mouseMoved", "mouseReleased").Replace("}", ",\"button\":\"left\",\"clickCount\":1}"));
                }
                await Task.Delay(450);
            };
            await core.ExecuteScriptAsync("monitorShadeNavigate('Brightness')"); await Task.Delay(350);
            await pointer("#main", true);
            await check("document.querySelector('#settingsSidebar').clientWidth===80 && getComputedStyle(document.querySelector('.nav>span')).opacity==='0' && document.querySelector('#settingsSearch').inert", "Idle sidebar shows icons and keeps its hidden search field out of the tab order");
            await core.ExecuteScriptAsync("window.sidebarMainRect=JSON.stringify(document.querySelector('#main').getBoundingClientRect().toJSON())");
            using (var output = File.Create(path + ".sidebar-collapsed.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
            await pointer(".nav[data-page=Brightness]", false);
            await check("document.querySelector('#settingsSidebar').clientWidth===244 && getComputedStyle(document.querySelector('.nav>span')).opacity==='1' && JSON.stringify(document.querySelector('#main').getBoundingClientRect().toJSON())===window.sidebarMainRect", "Hover reveals menu labels without moving or resizing the settings page");
            using (var output = File.Create(path + ".sidebar-expanded.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
            await pointer("#main", false);
            await check("document.querySelector('#settingsSidebar').clientWidth===80 && getComputedStyle(document.querySelector('.nav>span')).opacity==='0'", "Leaving the menu returns to icons without requiring a click");
            await pointer("#openSearch", true);
            await pointer("#main", false);
            await check("document.activeElement.id==='settingsSearch' && document.querySelector('#settingsSidebar').clientWidth===244", "Clicking the magnifier focuses search and holds the sidebar open after pointer exit");
            await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').value='Backspace';document.querySelector('#settingsSearch').dispatchEvent(new Event('input'))");
            using (var output = File.Create(path + ".sidebar-search.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
            await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}))"); await Task.Delay(550);
            await check("document.activeElement.id==='resizeFeature' && !document.querySelector('#Layout').hidden && document.querySelector('#settingsSidebar').clientWidth===80", "Search selection focuses the target setting and releases the expanded sidebar");
            await core.ExecuteScriptAsync("document.dispatchEvent(new KeyboardEvent('keydown',{key:'f',ctrlKey:true,bubbles:true}))");
            await check("document.activeElement.id==='settingsSearch' && document.querySelector('#openSearch').getAttribute('aria-expanded')==='true'", "Ctrl+F opens search from a collapsed sidebar");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyDown\",\"key\":\"Escape\",\"code\":\"Escape\",\"windowsVirtualKeyCode\":27}");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyUp\",\"key\":\"Escape\",\"code\":\"Escape\",\"windowsVirtualKeyCode\":27}");
            await check("document.activeElement.id==='openSearch' && document.querySelector('#openSearch').getAttribute('aria-expanded')==='false' && !document.querySelector('#navigation').hidden", "Escape closes search, restores the categories, and returns focus to the magnifier");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyDown\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9}");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyUp\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9}");
            await check("document.activeElement.classList.contains('nav') && document.querySelector('#openSearch').getAttribute('aria-expanded')==='true'", "Keyboard Tab skips collapsed search and reveals the focused navigation label");
            await pointer("#openSearch", true);
            await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').value='font';document.querySelector('#settingsSearch').dispatchEvent(new Event('input'))");
            await pointer("#main", true);
            await check("document.querySelector('#settingsSidebar').clientWidth===80 && document.querySelector('#settingsSearch').value==='' && !document.querySelector('#navigation').hidden", "An outside click clears search and restores the compact icon rail");
            await core.ExecuteScriptAsync("document.querySelector('#Language').value='1';document.querySelector('#Language').dispatchEvent(new Event('change'))");
            await pointer(".nav[data-page=General]", false);
            await check("document.querySelector('#openSearch').getAttribute('aria-label')==='Search settings' && [...document.querySelectorAll('.nav>span')].every(e=>e.getBoundingClientRect().right<e.parentElement.getBoundingClientRect().right-20)", "English menu labels fit the expanded rail and the magnifier has a localized accessible name");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}");
            await check("getComputedStyle(document.querySelector('#settingsSidebar')).transitionDuration.split(',').every(t=>parseFloat(t)===0)", "Reduced motion disables sidebar expansion animation");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[]}");
            await core.ExecuteScriptAsync("document.querySelector('#Language').value='0';document.querySelector('#Language').dispatchEvent(new Event('change'))");
            await pointer("#main", true);
        }
    }
}

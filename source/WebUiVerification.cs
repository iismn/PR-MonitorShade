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
                            report.Add("INFO: UI state " + await core.ExecuteScriptAsync("JSON.stringify({error:window.monitorShadeError,master:monitorShadeState.master,monitors:monitorShadeState.monitors.map(m=>m.percent),number:document.querySelector('#masterPercent')._value,target:document.querySelector('#masterPercent')._target})"));
                            if (name.Contains("translation")) report.Add("INFO: Untranslated text " + await core.ExecuteScriptAsync("JSON.stringify([...document.querySelectorAll('p,label,h1,h2,summary,button,.sub-label,.monitor-model')].filter(n=>/[가-힣]/.test(n.textContent)).map(n=>n.textContent))"));
                            if (name.Contains("align their labels")) report.Add("INFO: Brightness alignment " + await core.ExecuteScriptAsync("window.brightnessAlignment"));
                            if (name.Contains("disclosure") || name.Contains("topic height")) report.Add("INFO: Disclosure measurements " + await core.ExecuteScriptAsync("window.disclosureResult"));
                            throw new Exception("FAIL: " + name + " => " + actual);
                        }
                        report.Add("PASS: " + name);
                    };
                    await core.ExecuteScriptAsync("document.fonts.ready.then(()=>window.fontsReady=true)");
                    await Task.Delay(800);
                    await check("!window.monitorShadeError && !!window.monitorShadeState", "Local Chromium UI loads without JavaScript errors");
                    await VerifyWelcome(core, path, check);
                    await check("document.title==='Display Manager.' && document.querySelector('.wordmark-prefix').textContent==='Display' && document.querySelector('#captionSection').textContent.trim()==='Brightness.' && !document.querySelector('.wordmark img,.wordmark svg')",
                        "The native title stays Display Manager and the text header identifies Brightness");
                    await core.ExecuteScriptAsync("Promise.all([document.fonts.load('600 16px SUIT','한글'),document.fonts.load('16px \"Space Grotesk\"','MonitorShade'),document.fonts.load('16px \"Space Mono\"','Ctrl')]).then(f=>window.newFontsLoaded=f.every(a=>a.length>0))");
                    await check("window.newFontsLoaded && getComputedStyle(document.body).fontFamily.includes('SUIT')", "All three embedded typefaces load from the app");
                    await check("getComputedStyle(document.querySelector('#masterPercent')).fontFamily.includes('Space Grotesk') && getComputedStyle(document.querySelector('#version')).fontFamily.includes('Space Mono')", "Brightness and shortcut typography use their assigned families");
                    await check("getComputedStyle(document.querySelector('.sync-row label')).fontWeight==='400' && getComputedStyle(document.querySelector('.monitor-name')).fontWeight==='600'", "Labels and headings use distinct Regular and SemiBold weights");
                    await check("monitorShadeState.font==='SUIT'", "SUIT is the default Korean appearance setting");
                    if (!core.Settings.IsNonClientRegionSupportEnabled) throw new Exception("Native draggable regions disabled");
                    report.Add("PASS: Chromium native caption dragging/double-click support is enabled");
                    WebLiveVerification.CheckResizeEdges(form, report, false);
                    await check("document.querySelectorAll('.monitor-card').length===2", "Two preview monitors are rendered");
                    await check("document.querySelector('.device-art[data-shape=monitor] svg') && document.querySelector('.device-art[data-shape=portrait] svg')", "Landscape and portrait displays use their own contour artwork");
                    form.PreviewDiscovery(6);
                    await check("document.querySelectorAll('.monitor-card').length===1 && document.querySelector('.device-art[data-shape=notebook] svg')", "An internal laptop panel uses notebook artwork in the same line style");
                    form.PreviewDiscovery(3);
                    await check("!document.querySelector('.monitor-symbol,.screen-icon')", "Monitor headings omit decorative screen icons");
                    await VerifyBrightnessAlignment(check);
                    await check(@"(() => {
                        const switchControl = document.querySelector('#BrightnessSync');
                        const square = [...document.querySelectorAll('input[type=checkbox]')].every(input =>
                            getComputedStyle(input).borderRadius === '0px' &&
                            getComputedStyle(input).backgroundColor === 'rgba(0, 0, 0, 0)');
                        const checked = document.querySelector('.monitor-linked input:checked');
                        return square && !!checked && getComputedStyle(checked, '::after').content !== 'none' &&
                            getComputedStyle(switchControl, '::after').borderRadius === '0px';
                    })()", "Switches and outline-only checkboxes have square corners");
                    form.PreviewDiscovery(0);
                    await check("document.querySelectorAll('.monitor-card').length===1", "Disconnect removes the old brightness card without reopening settings");
                    form.PreviewDiscovery(1);
                    await check("document.querySelectorAll('.monitor-card').length===2 && document.querySelector('.monitor-card input[type=range]').disabled && document.querySelector('.monitor-card input[type=checkbox]').disabled", "A new unsupported monitor appears with both brightness controls disabled");
                    await check("document.querySelector('.monitor-card .ddc-label').textContent.includes('사용 불가') && document.querySelector('.monitor-card .monitor-percent').hidden && document.querySelector('.monitor-card .monitor-error').textContent.includes('미지원')", "Unavailable DDC is explained without displaying a false zero-percent reading");
                    await check("document.querySelector('#ddcDetails summary').textContent.includes('External display') && document.querySelector('#ddcDetails summary').textContent.includes('DDC/CI 사용 불가') && !document.querySelector('#ddcDetails summary').textContent.includes('DISPLAY9')", "Diagnostics show an unsupported monitor by model without exposing the raw device name");
                    await check("document.querySelector('.monitor-card .monitor-model').textContent.includes('External display') && !document.querySelectorAll('.monitor-card input[type=range]')[1].disabled", "New left-hand monitor is ordered correctly while the other monitor remains adjustable");
                    using (var output = File.Create(path + ".ddc-unavailable.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    form.PreviewDiscovery(2);
                    await check("[...document.querySelectorAll('.monitor-card input[type=range]')].every(s=>!s.disabled) && document.querySelector('.monitor-card .monitor-percent').hidden===false", "A delayed DDC response enables brightness without a manual refresh");
                    await check("document.querySelector('#ddcDetails .ddc-monitor-status').textContent==='DDC/CI 지원'", "Diagnostics update when a connected monitor starts responding");
                    form.PreviewDiscovery(3);
                    await check("document.querySelectorAll('.nav').length===7", "The menu and all six settings pages are available");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Protection')");
                    await check("document.querySelector('#Protection.active') && document.querySelectorAll('#displayMap button').length===2 && document.querySelector('#selectionCount').textContent==='2대 선택'",
                        "Protection uses the same two preview monitors and reports the selection");
                    await core.ExecuteScriptAsync("document.querySelector('#displayChoices button').focus();document.activeElement.click()");
                    await check("document.querySelector('#selectionCount').textContent==='1대 선택' && document.activeElement===document.querySelector('#displayChoices button')",
                        "Changing the monitor selection keeps keyboard focus on that monitor");
                    await core.ExecuteScriptAsync("document.activeElement.click()");
                    await check("document.querySelector('#selectionCount').textContent==='2대 선택'", "Protection choice can be restored without moving the pointer");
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
                    await check("document.querySelector('#masterPercent').textContent==='70' && document.querySelectorAll('.monitor-contours svg g').length===9", "Brightness readout and nine display contours render");
                    await core.ExecuteScriptAsync("window.originalRequestAnimationFrame=window.requestAnimationFrame;window.requestAnimationFrame=callback=>originalRequestAnimationFrame(now=>callback(now-80))");
                    foreach (int percent in new[] { 0, 100, 70 }) {
                        await core.ExecuteScriptAsync("document.querySelector('#masterRange').value=" + percent + ";document.querySelector('#masterRange').dispatchEvent(new Event('input',{bubbles:true}))"); await Task.Delay(400);
                        await check("document.querySelector('#masterPercent').textContent==='" + percent + "' && monitorShadeState.monitors.every(m=>m.percent===" + percent + ")", "Large percentage stays synchronized at " + percent + " percent");
                    }
                    await core.ExecuteScriptAsync("window.requestAnimationFrame=window.originalRequestAnimationFrame");
                    await check("!window.monitorShadeError", "Rapid updates keep the brightness readout valid");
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
                    await check("monitorShadeState.palette.light && document.body.classList.contains('light')", "White theme applies to the work area");
                    await core.ExecuteScriptAsync("document.querySelector('#UseBackdrop').click()");
                    await check("!document.body.classList.contains('glass') && !monitorShadeState.glass && getComputedStyle(document.querySelector('.app-shell')).backgroundColor==='rgb(255, 255, 255)'", "Turning blur off makes the entire work area opaque");
                    await core.ExecuteScriptAsync("document.querySelector('#UseBackdrop').click();document.querySelector('#AppearanceMode').value='2';document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))");
                    await check("monitorShadeState.fields.UseBackdrop && !monitorShadeState.palette.light", "Black theme and blur preference apply");
                    await check("!monitorShadeState.glass || (getComputedStyle(document.querySelector('.app-shell')).backgroundColor.startsWith('color(') && getComputedStyle(document.querySelector('.master-card')).backgroundColor.startsWith('color('))", "When Acrylic is active the main surface and brightness panel let the backdrop through");
                    foreach (string page in new[] { "Protection", "Layout", "Shortcuts", "Help", "General", "Brightness" }) {
                        await core.ExecuteScriptAsync("monitorShadeNavigate('" + page + "')"); await Task.Delay(400);
                        await check("!document.querySelector('#" + page + "').hidden && !window.monitorShadeError", page + " page renders");
                        await check("document.querySelector('#main').scrollWidth<=document.querySelector('#main').clientWidth+1", page + " page fits without horizontal clipping");
                        if (page == "Protection") using (var image = File.Create(path + ".protection.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
                        if (page == "Layout") {
                            await check("document.querySelector('.scale-feature').textContent.includes('Backspace') && document.querySelector('.scale-feature').textContent.includes('70%')", "Monitor-ratio resize cycle is discoverable on the layout page");
                        }
                        if (page == "Help") {
                            await check("[...document.querySelectorAll('.help-topic')].length===6 && [...document.querySelectorAll('.help-topic')].every(topic=>topic.querySelector('li strong').textContent==='기능:' && [...topic.querySelectorAll('li strong')].some(label=>label.textContent==='주의:'))", "Each Korean help topic starts with its function and has a note in the list");
                            await check("[...document.querySelectorAll('.ddc-monitor-title strong')].map(e=>e.textContent).join('|')==='모니터 2 · PG27UCWM|모니터 1 · PG27UCWM' && [...document.querySelectorAll('.ddc-monitor summary')].every(e=>!e.textContent.includes('DISPLAY'))", "Diagnostics use the same monitor numbers as the protection map");
                            await core.ExecuteScriptAsync("document.querySelector('.ddc-monitor summary').click()");
                            await check("document.querySelector('.ddc-monitor[open] code').textContent==='DISPLAY5' && document.querySelector('.ddc-monitor[open] li').textContent.includes('Windows 장치 이름:')", "The original Windows name is available in expanded monitor details");
                            await core.ExecuteScriptAsync("document.querySelector('.ddc-monitor summary').click()");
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
                    await check("document.querySelector('#AppearanceMode').options[1].text==='White' && document.querySelector('[data-caption=close]').getAttribute('aria-label')==='Close'", "Dynamic options and accessibility names use English");
                    await check("[...document.querySelectorAll('.page,nav,aside')].every(e=>![...e.querySelectorAll('p,li,label,h1,h2,h3,summary,button,.sub-label,.monitor-model')].some(n=>/[가-힣]/.test(n.textContent)))", "Every settings page and help list has an English translation");
                    await check("[...document.querySelectorAll('.help-topic')].every(topic=>topic.querySelector('li strong').textContent==='Function:' && [...topic.querySelectorAll('li strong')].some(label=>label.textContent==='Note:')) && document.querySelector('.ddc-monitor-title strong').textContent==='Monitor 2 · PG27UCWM'", "English help uses the same lists and user-facing monitor labels");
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
                    await check("getComputedStyle(document.querySelector('.card')).borderRadius==='0px'", "Settings panels use square corners");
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
                    await core.ExecuteScriptAsync("document.querySelector('#AppearanceMode').value='2';document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))"); await Task.Delay(1500);
                    await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
                    using (var output = File.Create(path + ".night.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await core.ExecuteScriptAsync("document.querySelector('#AppearanceMode').value='1';document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))"); await Task.Delay(1500);
                    await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
                    await core.ExecuteScriptAsync("monitorShadeNavigate('Layout')"); await Task.Delay(450);
                    await core.ExecuteScriptAsync("document.activeElement.blur()");
                    using (var output = File.Create(path + ".layout.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                    await VerifyRedesign(core, path, check);
                    await VerifyHelpMotion(form, core, check);
                    await CaptureDesignReview(form, core, path, check);
                    form.VerifyTrayBrightness((ok, name) => {
                        if (!ok) throw new Exception("FAIL: " + name);
                        report.Add("PASS: " + name);
                    });
                    report.Add("INFO: No DDC writes, hotkey registrations or preferences changes in preview mode");
                    result = 0;
                } catch (Exception e) { report.Add(e.ToString()); }
                finally { File.WriteAllLines(path, report); form.AllowSystemExit(); form.Close(); app.Shutdown(); }
            };
            form.Show(); app.Run(); return result;
        }

        private static async Task VerifyWelcome(CoreWebView2 core, string path, Func<string, string, Task> check)
        {
            await check("!document.querySelector('#welcome').hidden && document.querySelector('#settingsShell').inert && document.querySelector('#welcomeTitle').textContent===document.title",
                "Opening the app shows the welcome page and keeps settings controls out of the tab order");
            await check(@"(() => {
                const source = document.querySelector('.welcome-art svg');
                const target = document.querySelector('[data-destination=Brightness] .module-art svg');
                return source.innerHTML === target.innerHTML && source.getAttribute('viewBox') === target.getAttribute('viewBox') &&
                    document.querySelector('#captionSection').textContent.trim() === 'Manager.';
            })()", "The landing and brightness card use the same line artwork");
            await core.ExecuteScriptAsync(@"window.welcomeAppearance = monitorShadeState.fields.AppearanceMode.value;
                document.querySelector('#AppearanceMode').value='1';
                document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))");
            await check("monitorShadeState.palette.light", "Welcome uses the selected light theme");
            await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
            using (var image = File.Create(path + ".welcome.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
            await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", "{\"width\":320,\"height\":568,\"deviceScaleFactor\":1,\"mobile\":false}");
            await check(@"(() => {
                const button = document.querySelector('#openDisplaySettings').getBoundingClientRect();
                const picture = document.querySelector('.welcome-art').getBoundingClientRect();
                return picture.top >= 0 && picture.bottom <= button.top && button.left >= 0 &&
                    button.right <= innerWidth && button.bottom <= innerHeight;
            })()", "Welcome artwork and entry button fit a narrow window");
            await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
            await core.ExecuteScriptAsync(@"document.querySelector('#AppearanceMode').value='2';
                document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))");
            await check("!monitorShadeState.palette.light", "Welcome uses the selected dark theme");
            await core.ExecuteScriptAsync("document.documentElement.style.background='rgb('+monitorShadeState.palette.background+')'");
            using (var image = File.Create(path + ".welcome-dark.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
            await core.ExecuteScriptAsync(@"document.documentElement.style.removeProperty('background');
                document.querySelector('#AppearanceMode').value=welcomeAppearance;
                document.querySelector('#AppearanceMode').dispatchEvent(new Event('change'))");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"no-preference\"}]}");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"mouseWheel\",\"x\":340,\"y\":240,\"deltaX\":0,\"deltaY\":-90}");
            await check("!document.querySelector('#welcome').hidden && !document.querySelector('.workspace-track').getAnimations().length", "Scrolling up keeps the welcome page open");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"mouseWheel\",\"x\":340,\"y\":240,\"deltaX\":0,\"deltaY\":28}");
            await check("!document.querySelector('#welcome').hidden && document.querySelector('.workspace-track').style.transform !== '' && document.querySelector('.workspace-track').style.transform !== 'translateY(-100%)'",
                "A small scroll moves both screens partway without committing the transition");
            await check(@"(() => {
                const art = document.querySelector('.entry-art');
                return !!art && art.getAttribute('aria-hidden')==='true' &&
                    art.style.transform.includes('scale(') &&
                    parseFloat(art.style.transform.split('scale(')[1]) < 1 &&
                    getComputedStyle(document.querySelector('.welcome-art')).visibility==='hidden';
            })()", "Landing art follows the scroll and shrinks without showing a duplicate");
            await check("!document.querySelector('#welcome').hidden && getComputedStyle(document.querySelector('.workspace-track')).transform==='none' && !document.querySelector('.entry-art')",
                "A small scroll settles back to the welcome screen");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"mouseWheel\",\"x\":340,\"y\":240,\"deltaX\":0,\"deltaY\":52}");
            await check("document.querySelector('.workspace-track').getAnimations().some(a=>a.effect.getKeyframes().at(-1).transform==='translateY(-100%)')",
                "One small wheel detent starts a single uninterrupted landing animation");
            const string settingsOpened = "document.querySelector('#welcome').hidden && !document.querySelector('#settingsShell').inert && document.activeElement.id==='OverviewTitle' && getComputedStyle(document.querySelector('.workspace-track')).transform==='none' && !document.querySelector('.entry-art')";
            await check(settingsOpened, "Scrolling down opens the display menu and focuses its title");
            await check("document.querySelector('#captionSection').textContent==='s.' && !document.querySelector('.wordmark-tail > [aria-hidden=true]')",
                "The display menu header settles to Displays");
            await check("document.querySelectorAll('.module-card').length===4 && !document.querySelector('#quickBrightness').disabled && !document.querySelector('#quickProtection').disabled",
                "One action exposes the four primary destinations and both quick controls");
            await check(@"(() => {
                const page = document.querySelector('#Overview').getBoundingClientRect();
                return [...document.querySelectorAll('.quick-controls input')].every(input => {
                    const box = input.getBoundingClientRect();
                    return box.top >= page.top && box.bottom <= page.bottom && box.right <= page.right;
                });
            })()", "Quick settings controls are initially visible without additional scrolling");
            await core.ExecuteScriptAsync("window.captionX=document.querySelector('.wordmark-prefix').getBoundingClientRect().left;document.querySelector('[data-destination=Layout]').click()");
            await check(@"(() => {
                const layout = document.querySelector('#Layout');
                const h = document.querySelector('#main').clientHeight;
                return layout.getAnimations().some(a=>a.effect.getKeyframes()[0].transform === 'translateY(' + (h * 3) + 'px)') &&
                    !document.querySelector('#Brightness').hidden && document.querySelector('#Brightness').inert &&
                    !document.querySelector('#Protection').hidden && document.querySelector('#Protection').inert &&
                    document.querySelector('#captionSection').getAnimations().length > 0 &&
                    document.querySelector('.wordmark-prefix').getBoundingClientRect().left === window.captionX;
            })()", "The Layout card scrolls past intermediate pages while only the header suffix animates");
            await check("document.querySelectorAll('.page:not([hidden])').length===1 && document.activeElement.id==='LayoutTitle' && document.querySelector('#captionSection').textContent.trim()==='Layout.'",
                "The card jump lands on Layout and restores a single active page");
            await core.ExecuteScriptAsync("document.querySelector('#overviewSection').click()");
            await check("document.querySelector('#Layout').hidden && document.querySelector('[data-destination=Layout]')===document.activeElement",
                "Returning to the menu restores focus to the originating card");
            await core.ExecuteScriptAsync("document.querySelector('[data-destination=Brightness]').click()");
            await check("document.querySelector('#Overview').hidden && document.activeElement.id==='BrightnessTitle'",
                "One more action opens individual brightness controls");
            await core.ExecuteScriptAsync(@"const spacer = document.createElement('div');
                spacer.id = 'scrollFixture'; spacer.style.height = '1500px'; document.querySelector('#Brightness').append(spacer)");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"mouseWheel\",\"x\":340,\"y\":240,\"deltaX\":0,\"deltaY\":2600}");
            await check(@"(() => {
                const page = document.querySelector('#Brightness');
                return page.classList.contains('active') && page.scrollTop > 0 &&
                    page.scrollHeight - page.clientHeight - page.scrollTop <= 1;
            })()", "A wheel gesture reads the full current page before navigating");
            await core.ExecuteScriptAsync(@"(() => {
                const page = document.querySelector('#Brightness');
                page.scrollTop = page.scrollHeight - page.clientHeight - 12;
                const tick = () => page.dispatchEvent(new WheelEvent('wheel', { deltaY: 52, bubbles: true, cancelable: true }));
                tick();
                page.scrollTop = page.scrollHeight;
                tick();
            })()");
            await check("document.querySelector('#Protection').getAnimations().some(a=>a.effect.getKeyframes()[0].transform==='translateY('+document.querySelector('#main').clientHeight+'px)')",
                "Scrolling past the bottom brings the next section in from below");
            await check("document.querySelector('#Brightness').hidden && document.activeElement.id==='ProtectionTitle' && document.querySelector('[aria-current=page]').dataset.page==='Protection'",
                "Section navigation updates focus and the active sidebar item");
            await core.ExecuteScriptAsync(@"(() => {
                const emit = (page, delta) => document.querySelector(page).dispatchEvent(new WheelEvent('wheel', { deltaY: delta, bubbles: true, cancelable: true }));
                const protection = document.querySelector('#Protection');
                protection.scrollTop = protection.scrollHeight;
                emit('#Protection', 52);
                setTimeout(() => emit('#Layout', -52), 90);
            })()");
            await check("document.querySelector('#Protection.active') && document.querySelector('#Layout').hidden && document.activeElement.id==='ProtectionTitle'",
                "Reversing the wheel midway returns to the current page without waiting");
            await core.ExecuteScriptAsync("document.querySelector('#Protection').scrollTop=0");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"mouseWheel\",\"x\":340,\"y\":240,\"deltaX\":0,\"deltaY\":-90}");
            await check("document.querySelector('#Protection').hidden && document.activeElement.id==='BrightnessTitle' && document.querySelector('#Brightness').scrollTop>0",
                "Scrolling up at the top returns to the bottom of the previous section");
            await core.ExecuteScriptAsync("document.querySelector('#scrollFixture').remove();document.querySelector('#Brightness').scrollTop=0");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"mouseWheel\",\"x\":340,\"y\":240,\"deltaX\":0,\"deltaY\":-90}");
            await check(settingsOpened, "An upward gesture from brightness returns to the card menu");
            await core.ExecuteScriptAsync("document.querySelector('#Overview').scrollTop=0");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"mouseWheel\",\"x\":340,\"y\":240,\"deltaX\":0,\"deltaY\":-90}");
            await check("!!document.querySelector('.entry-art') && getComputedStyle(document.querySelector('.welcome-art')).visibility==='hidden'",
                "Returning to the landing reverses the monitor illustration transition");
            await check("!document.querySelector('#welcome').hidden && document.querySelector('#settingsShell').inert && document.activeElement.id==='openDisplaySettings' && getComputedStyle(document.querySelector('.workspace-track')).transform==='none'",
                "A new upward gesture at the top returns to the welcome screen and restores focus");
            await core.ExecuteScriptAsync("document.querySelector('#openDisplaySettings').click()");
            await check(settingsOpened,
                "Re-entering settings restores the active category");

            core.Reload();
            await check("!!monitorShadeState && !document.querySelector('#welcome').hidden && document.querySelector('#settingsShell').inert", "A new page load starts at the welcome screen");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}");
            await core.ExecuteScriptAsync(@"(() => {
                document.querySelector('#openDisplaySettings').click();
                window.openedImmediately = document.querySelector('#welcome').hidden;
            })()");
            await check("openedImmediately && " + settingsOpened, "The settings button opens immediately with reduced motion");
            await core.ExecuteScriptAsync("document.querySelector('#quickBrightness').value=61;document.querySelector('#quickBrightness').dispatchEvent(new Event('input',{bubbles:true}))");
            await check("monitorShadeState.monitors.every(m=>m.percent===61) && document.querySelector('#quickBrightnessValue').textContent==='61%'",
                "Quick brightness applies one value to both preview monitors");
            await core.ExecuteScriptAsync("document.querySelector('#quickProtection').click()");
            await check("!monitorShadeState.fields.WatchEnabled && !document.querySelector('#WatchEnabled').checked",
                "The quick protection switch shares the existing monitoring setting");
            await core.ExecuteScriptAsync("document.querySelector('#quickProtection').click()");
            await check("monitorShadeState.fields.WatchEnabled", "The overview can restore automatic monitoring directly");
            await core.ExecuteScriptAsync("document.querySelector('#nextSection').click()");
            await check("document.querySelector('#Overview').hidden && document.activeElement.id==='BrightnessTitle' && !document.querySelector('#Brightness').getAnimations().length",
                "The next-section button respects reduced motion and moves focus");
            await core.ExecuteScriptAsync("document.querySelector('#previousSection').click()");
            await check(settingsOpened, "The previous-section button follows the same order");
            await core.ExecuteScriptAsync("document.querySelector('#nextSection').click()");
            await check("document.querySelector('#Brightness.active') && document.querySelector('#quickBrightness').value==='61'",
                "The overview and brightness detail keep the same brightness value");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[]}");
        }

        private static async Task VerifyRedesign(CoreWebView2 core, string path, Func<string, string, Task> check)
        {
            await core.ExecuteScriptAsync("document.activeElement.blur();document.querySelector('#settingsSidebar').dispatchEvent(new PointerEvent('pointerleave',{pointerType:'mouse'}));window.mainBeforeSidebar=document.querySelector('#main').getBoundingClientRect().x");
            await check("!document.querySelector('#settingsSidebar').classList.contains('expanded') && [...document.querySelectorAll('.nav > span')].every(label=>getComputedStyle(label).visibility==='hidden')", "The navigation shows only icons by default");
            await core.ExecuteScriptAsync("document.querySelector('#settingsSidebar').dispatchEvent(new PointerEvent('pointerenter',{pointerType:'mouse'}))");
            await check("document.querySelector('#settingsSidebar').clientWidth>=200 && getComputedStyle(document.querySelector('[data-page=Protection] > span')).opacity==='1' && document.querySelector('#main').getBoundingClientRect().x===window.mainBeforeSidebar", "Hover expands the whole sidebar over the page without shifting content");
            await core.ExecuteScriptAsync("document.querySelector('#settingsSidebar').dispatchEvent(new PointerEvent('pointerleave',{pointerType:'mouse'}))");
            await check("document.querySelector('#settingsSidebar').clientWidth===63 && getComputedStyle(document.querySelector('.nav > span')).visibility==='hidden'", "Leaving the sidebar folds it back to the icon rail");
            await core.ExecuteScriptAsync("document.querySelector('#openSearch').focus()");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyDown\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9}");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyUp\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9}");
            await check("document.activeElement.dataset.page==='Overview' && document.querySelector('#settingsSidebar').classList.contains('expanded') && getComputedStyle(document.querySelector('[data-page=Brightness] > span')).visibility==='visible'", "Keyboard Tab expands the sidebar and shows menu labels");
            await core.ExecuteScriptAsync("document.activeElement.blur()");
            await core.ExecuteScriptAsync("monitorShadeNavigate('Brightness')");
            await check("!document.querySelector('#Brightness').hidden", "Brightness page returns from layout");
            await core.ExecuteScriptAsync("document.querySelector('#editMaster').click()");
            await check("document.querySelector('#brightnessDialog').open && document.activeElement.id==='masterNumber'", "Selecting the readout opens the number editor and focuses the input");
            await Task.Delay(320);
            using (var output = File.Create(path + ".brightness-editor.png")) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
            await core.ExecuteScriptAsync("document.querySelector('#masterNumber').value='101';document.querySelector('#brightnessForm').requestSubmit()");
            await check("document.querySelector('#brightnessDialog').open && document.querySelector('#brightnessError').textContent.length>0 && monitorShadeState.master.percent===70", "Invalid values keep the editor open and preserve brightness");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyDown\",\"key\":\"Escape\",\"code\":\"Escape\",\"windowsVirtualKeyCode\":27}");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyUp\",\"key\":\"Escape\",\"code\":\"Escape\",\"windowsVirtualKeyCode\":27}");
            await check("!document.querySelector('#brightnessDialog').open && document.activeElement.id==='editMaster' && monitorShadeState.master.percent===70", "Escape cancels and returns focus to the percentage");
            await core.ExecuteScriptAsync("document.querySelector('#editMaster').click();document.querySelector('#masterNumber').value='63';document.querySelector('#brightnessForm').requestSubmit()");
            await check("!document.querySelector('#brightnessDialog').open && monitorShadeState.monitors.every(m=>m.percent===63)", "Submitting an exact brightness updates both demo monitors");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}");
            await check("matchMedia('(prefers-reduced-motion: reduce)').matches && getComputedStyle(document.querySelector('.nav')).transitionDuration.split(',').every(t=>parseFloat(t)===0)", "Reduced motion turns off control animations");
            foreach (var size in new[] { new[] { 320, 568 }, new[] { 393, 852 }, new[] { 852, 393 }, new[] { 1200, 700 }, new[] { 1500, 940 } })
            {
                string dimensions = size[0] + "x" + size[1];
                await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",
                    "{\"width\":" + size[0] + ",\"height\":" + size[1] + ",\"deviceScaleFactor\":1,\"mobile\":false}");
                foreach (var page in new[] { "Overview", "Protection", "Layout", "Shortcuts", "General", "Help", "Brightness" })
                {
                    await core.ExecuteScriptAsync("monitorShadeNavigate('" + page + "')");
                    await check("!document.querySelector('#" + page + "').hidden && document.querySelector('#" + page + "').scrollWidth<=document.querySelector('#" + page + "').clientWidth+1",
                        page + " fits at " + dimensions);
                }
                await VerifyBrightnessAlignment(check);
                if (size[0] <= 393)
                {
                    await core.ExecuteScriptAsync("document.dispatchEvent(new KeyboardEvent('keydown',{key:'f',ctrlKey:true,bubbles:true}))");
                    await check("document.activeElement.id==='settingsSearch' && document.querySelector('#settingsSidebar').classList.contains('search-open')", "Ctrl+F opens compact search at " + dimensions);
                    await core.ExecuteScriptAsync("document.querySelector('#settingsSearch').dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}))");
                    await check("document.activeElement.id==='openSearch' && !document.querySelector('#settingsSidebar').classList.contains('search-open')", "Escape restores compact navigation at " + dimensions);
                }
            }
            await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[]}");
        }
        private static async Task VerifyHelpMotion(SettingsForm form, CoreWebView2 core, Func<string, string, Task> check)
        {
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"no-preference\"}]}");
            await core.ExecuteScriptAsync("monitorShadeNavigate('Help')");
            await check("document.querySelector('#Help.active') && document.querySelectorAll('.page:not([hidden])').length===1", "Help motion review starts on the settled page");
            await core.ExecuteScriptAsync(@"window.disclosureChecks = (async () => {
                const wait = ms => new Promise(resolve => setTimeout(resolve, ms));
                const frame = () => new Promise(resolve => requestAnimationFrame(resolve));
                const size = element => element.getBoundingClientRect().height;
                const test = async selector => {
                    const detail = document.querySelector(selector), summary = detail.querySelector('summary');
                    const sample = async duration => {
                        const heights = [];
                        const start = performance.now();
                        do { await frame(); heights.push(size(detail)); }
                        while (performance.now() - start < duration);
                        return heights;
                    };
                    summary.scrollIntoView({ block: 'nearest' });
                    await frame();
                    const closed = size(detail);
                    summary.click();
                    const opening = await sample(260);
                    const open = size(detail);
                    summary.click();
                    const closing = await sample(200);
                    const final = size(detail);
                    const between = height => height > closed + 1 && height < open - 1;
                    return { closed, open, final,
                        openingMidpoints: opening.filter(between).length, closingMidpoints: closing.filter(between).length,
                        passed: opening.some(between) && closing.some(between) &&
                            !detail.open && Math.abs(final - closed) < 1 };
                };
                const topic = await test('.help-topic');
                const parent = document.querySelector('.help-topic:last-child');
                parent.open = true; await wait(260);
                const licenses = await test('.help-licenses');
                parent.open = false; await wait(200);
                const display = await test('.ddc-monitor');
                const item = document.querySelector('.help-topic');
                item.querySelector('summary').click(); await frame(); await frame();
                item.querySelector('summary').click(); await wait(200);
                return { topic, licenses, display, reversed: !item.open && Math.abs(size(item) - size(item.querySelector('summary'))) < 1 };
            })().then(result => window.disclosureResult = result)");
            await Task.Delay(1100);
            await check("window.disclosureResult?.topic.passed", "Help topic height animates on both opening and closing");
            await check("window.disclosureResult?.licenses.passed && window.disclosureResult?.display.passed", "Licenses and monitor diagnostics use the same disclosure motion");
            await check("window.disclosureResult?.reversed", "Rapid reversal settles without leaving partially visible help content");

            await core.ExecuteScriptAsync("window.helpMonitor=document.querySelectorAll('.ddc-monitor')[1];helpMonitor.open=true;helpMonitor.querySelector('summary').focus()");
            form.PreviewDiscovery(1);
            form.BrowserUi.Publish();
            await check("helpMonitor.isConnected && helpMonitor.open && document.activeElement===helpMonitor.querySelector('summary') && !!document.querySelector('.ddc-monitor[data-monitor=new-monitor]')",
                "Refreshing diagnostic rows preserves an existing expanded row and keyboard focus");
            form.PreviewDiscovery(3);
            form.BrowserUi.Publish();
            await check("document.querySelectorAll('.ddc-monitor').length===2 && helpMonitor.isConnected", "Reconnecting displays keeps the matching diagnosis row");
            await core.ExecuteScriptAsync("helpMonitor.open=false;document.querySelector('#Help').scrollTop=0;document.querySelector('#HelpTitle').tabIndex=-1;document.querySelector('#HelpTitle').focus()");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyDown\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9}");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyUp\",\"key\":\"Tab\",\"code\":\"Tab\",\"windowsVirtualKeyCode\":9}");
            await check("document.activeElement===document.querySelector('.help-topic summary')", "Keyboard focus reaches the first native disclosure");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyDown\",\"key\":\" \",\"code\":\"Space\",\"text\":\" \",\"windowsVirtualKeyCode\":32}");
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", "{\"type\":\"keyUp\",\"key\":\" \",\"code\":\"Space\",\"windowsVirtualKeyCode\":32}");
            await check("document.querySelector('.help-topic').open && document.activeElement===document.querySelector('.help-topic summary')", "Space activates a disclosure and keeps its keyboard focus");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}");
            await core.ExecuteScriptAsync("document.querySelector('.help-topic summary').click()");
            await check(@"(() => {
                const item = document.querySelector('.help-topic');
                const height = element => element.getBoundingClientRect().height;
                return !item.open && Math.abs(height(item) - height(item.querySelector('summary'))) < 1 &&
                    getComputedStyle(item, '::details-content').transitionDuration.split(',').every(t => parseFloat(t) === 0);
            })()", "Reduced motion immediately collapses help content");
        }

        private static async Task CaptureDesignReview(SettingsForm form, CoreWebView2 core, string path, Func<string, string, Task> check)
        {
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}");
            await check("!document.querySelector('#brightnessDialog').open && getComputedStyle(document.querySelector('#brightnessDialog')).display==='none'",
                "The brightness sheet fully closes before rendering other settings");
            foreach (var view in new[] { new { Width = 1280, Height = 800, Light = true, Theme = "light" },
                                         new { Width = 1280, Height = 800, Light = false, Theme = "dark" },
                                         new { Width = 393, Height = 852, Light = true, Theme = "compact" } })
            {
                await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride",
                    "{\"width\":" + view.Width + ",\"height\":" + view.Height + ",\"deviceScaleFactor\":1,\"mobile\":false}");
                form.WebCommand(new Dictionary<string, object> { { "action", "field" }, { "name", "UseBackdrop" }, { "value", false } });
                form.WebCommand(new Dictionary<string, object> { { "action", "field" }, { "name", "AppearanceMode" }, { "value", view.Light ? 1 : 2 } });
                form.BrowserUi.Publish();
                string baseColor = view.Light ? "rgb(255, 255, 255)" : "rgb(0, 0, 0)";
                await check("getComputedStyle(document.body).backgroundColor==='" + baseColor + "'",
                    "Pure " + (view.Light ? "white" : "black") + " background in " + view.Theme + " review");
                foreach (var page in new[] { "Overview", "Brightness", "Protection", "Layout", "Shortcuts", "General", "Help" })
                {
                    await core.ExecuteScriptAsync("monitorShadeNavigate('" + page + "').then(()=>{document.getElementById('" + page + "').scrollTop=0;document.activeElement.blur()})");
                    await check("document.querySelector('.page.active').id==='" + page + "' && document.querySelector('.page.active').scrollWidth<=document.querySelector('.page.active').clientWidth+1 && getComputedStyle(document.querySelector('#brightnessDialog')).display==='none'",
                        page + " renders in " + view.Theme + " review");
                    using (var output = File.Create(path + ".design-" + view.Theme + "-" + page.ToLowerInvariant() + ".png"))
                        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                }
                await core.ExecuteScriptAsync("monitorShadeNavigate('Brightness').then(()=>document.querySelector('#editMaster').click())");
                await check("document.querySelector('#brightnessDialog').open && document.activeElement.id==='masterNumber' && getComputedStyle(document.querySelector('#brightnessDialog')).opacity==='1'",
                    "Brightness sheet is visible and focused in " + view.Theme + " review");
                using (var output = File.Create(path + ".design-" + view.Theme + "-brightness-sheet.png"))
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
                await core.ExecuteScriptAsync("document.querySelector('#closeBrightness').click()");
                await check("getComputedStyle(document.querySelector('#brightnessDialog')).display==='none'",
                    "Closing the sheet clears its overlay in " + view.Theme + " review");
            }
            form.PreviewDiscovery(5);
            form.BrowserUi.Publish();
            await check(@"(() => {
                const model = document.querySelector('.monitor-model');
                const controls = model.closest('.monitor-card').querySelector('.monitor-linked');
                return model.textContent.includes('UNBROKENIDENTIFIER') &&
                    model.scrollWidth <= model.clientWidth + 1 &&
                    model.getBoundingClientRect().right <= controls.getBoundingClientRect().left;
            })()", "A long Korean and English monitor name wraps without displacing controls");
            using (var output = File.Create(path + ".design-compact-long-model.png"))
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
            await core.ExecuteScriptAsync("document.querySelector('.monitor-card input[type=range]').focus()");
            form.PreviewDiscovery(4);
            form.BrowserUi.Publish();
            await check("document.querySelector('.monitor-cards .empty').textContent.includes('없습니다') && document.querySelector('#ddcDetails').textContent.includes('연결된 모니터가 없습니다') && document.querySelector('#masterRange').disabled && document.querySelector('#editMaster .unit').hidden && document.activeElement.id==='BrightnessTitle'",
                "Disconnecting every monitor shows the empty state, disables brightness and restores keyboard focus");
            using (var output = File.Create(path + ".design-compact-disconnected.png"))
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
            form.PreviewDiscovery(3);
            await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
            await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia", "{\"features\":[]}");
        }

        private static Task VerifyBrightnessAlignment(Func<string, string, Task> check)
        {
            return check(@"(() => {
                const q = (selector, root = document) => root.querySelector(selector);
                const rect = (selector, root) => q(selector, root).getBoundingClientRect();
                const near = (a, b) => Math.abs(a - b) < 1;
                const inset = (panel, leftItem, rightItem) => {
                    const bounds = panel.getBoundingClientRect();
                    return [rect(leftItem, panel).left - bounds.left, bounds.right - rect(rightItem, panel).right];
                };
                const sync = inset(q('.sync-row'), 'label', '#BrightnessSync');
                const master = inset(q('.master-card'), '.master-heading', '.stepper');
                const aligned = [...sync, ...master].every(edge => edge >= 15.5 && near(edge, master[0]));
                const cards = [...document.querySelectorAll('.monitor-card')].every(card =>
                    ['.monitor-name', '.monitor-model', '.ddc-label'].every(sel =>
                        near(rect(sel, card).left, rect('input[type=range]', card).left)) &&
                    ['.monitor-percent', '.monitor-linked input'].every(sel =>
                        near(rect(sel, card).right, rect('input[type=range]', card).right)));
                const slider = rect('#masterRange');
                const stepper = rect('.stepper');
                window.brightnessAlignment = { sync, master, aligned, cards, slider, stepper };
                return aligned && cards && near(slider.top, stepper.top) &&
                    near(slider.height, stepper.height) && slider.width > 40;
            })()", "Brightness panels share insets and align their labels, values and controls");
        }
    }
}

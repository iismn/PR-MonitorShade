'use strict';
// Adapt the shared settings surface to the macOS host before app.js binds it.
(() => {
  const $ = id => document.getElementById(id);
  const general = $('General');
  general.insertAdjacentHTML('beforeend',
    '<div class="card setting-row"><label for="M4Compatibility">M4Pro 멀티모니터 호환성<span class="sub-label">Razer Thunderbolt 4 독에서 PG27UCWM 두 대 중 한 대만 감지되면 120Hz로 복구합니다.</span></label><label class="monitor-linked"><input id="M4Compatibility" type="checkbox" data-field aria-label="M4Pro 멀티모니터 호환성"></label></div>' +
    '<p class="message" data-message="CompatibilityStatus"></p>' +
    '<div class="card setting-row"><label for="StartHidden">시작 시 창 숨기기</label><input id="StartHidden" class="switch" type="checkbox" data-field></div>' +
    '<div class="card setting-row"><span>모니터 환경</span><button data-button="Profiles">배치 저장 및 복구</button></div>' +
    '<div class="card setting-row"><span>창 배치</span><button data-button="Accessibility">손쉬운 사용 권한</button></div>');
  $('IgnoreWallpaper').parentNode.insertAdjacentHTML('beforebegin',
    '<div class="card"><div class="setting-row flat"><label for="Detection">감지 방식</label><select id="Detection" data-field></select></div><div id="captureRow" class="setting-row flat"><span class="sub-label" data-message="CaptureStatus"></span><button data-button="Capture">화면 기록 권한</button></div></div>');
  const extra = {};
  const tr = (ko,en) => {extra[ko]=en;return ko;};
  tr('M4Pro 멀티모니터 호환성','M4Pro multi-monitor compatibility');
  tr('Razer Thunderbolt 4 독에서 PG27UCWM 두 대 중 한 대만 감지되면 120Hz로 복구합니다.','Recover two PG27UCWM displays at 120 Hz when only one is detected on a Razer Thunderbolt 4 dock.');
  tr('모니터 환경','Display setups'); tr('배치 저장 및 복구','Save and restore layouts');
  tr('시작 시 창 숨기기','Hide window at launch');tr('손쉬운 사용 권한','Accessibility permission');
  tr('감지 방식','Detection mode');tr('화면 기록 권한','Screen Recording permission');
  tr('화면 내용 변화','Screen changes');tr('마우스·키보드 입력','Mouse and keyboard activity');
  tr('내장 화면','Built-in display');tr('macOS 밝기 및 키보드 밝기 키 연동','Follow macOS brightness and display keys');
  tr('모니터 연결 대기 중','Waiting for a display'); tr('자동 감시 중','Monitoring');
  tr('화면 기록 권한이 필요합니다.','Screen Recording permission is required.');
  tr('저장했습니다.','Saved.');tr('모니터를 선택하세요.','Select a monitor.');
  tr('자동 감시 꺼짐','Monitoring off');tr('저장을 누르면 단축키를 저장합니다.','Press Save to apply shortcuts.');
  tr('오전','AM');tr('오후','PM');tr('아침','Morning');tr('낮','Day');tr('저녁','Evening');tr('밤','Night');
  tr('내장 화면 밝기','Built-in brightness');tr('중앙 창 너비는 10~100%입니다.','Choose a center width from 10 to 100%.');
  tr('단축키를 저장한 후 사용하세요.','Save shortcuts to apply changes.');
  const replacements = [
    ['Windows에서 밝기를','macOS 내장 화면 밝기와 키보드의 밝기 키를 선택한 모니터에 연동합니다.','Link selected monitors to the built-in display brightness and keyboard brightness keys.'],
    ['밝기 단축키는 기본','기본 밝기 단축키는 Option + F2 / F3입니다. macOS 설정에 따라 Fn 키가 필요합니다.','Use Option + F2 / F3 to adjust brightness. Depending on macOS settings you may need Fn.'],
    ['nit는 Windows','nit는 모니터가 제공하는 휘도 정보이며 현재 밝기의 실측값이 아닙니다.','Nit values are display metadata, not measurements of current brightness.'],
    ['Win + 방향키','Control + Option + 방향키로 ½, ⅔, 전체 작업 영역을 순환합니다. Control + Option + Delete(⌦)로 중앙 16:9 창과 최대 크기를 전환합니다.','Control + Option + arrows cycle between half, two thirds and the work area. Control + Option + forward delete toggles a centered 16:9 window.'],
    ['Win + Backspace','Control + Option + Backspace로 가로와 세로를 50%, 70%, 100% 순으로 조절합니다.','Control + Option + Backspace cycles window width and height through 50%, 70% and 100%.'],
    ['Windows의 기본','창 배치에는 손쉬운 사용 권한이 필요합니다. 전체 화면이나 최소 크기가 지정된 창은 조절이 제한될 수 있습니다.','Window layout needs Accessibility permission. Full-screen and minimum-size windows can limit resizing.'],
    ['트레이 아이콘','메뉴 막대 아이콘에서 설정을 열 수 있습니다. 닫기 버튼은 창을 숨기고 종료 버튼은 앱을 종료합니다.','Open settings from the menu bar. Close hides the window. Exit quits the app.'],
    ['설정은 EXE','설정은 Mac에 저장합니다. 화면 비교는 메모리에서만 처리하며 저장하거나 전송하지 않습니다.','Settings stay on this Mac. Frames are compared in memory and are never saved or transmitted.'],
    ['설정 화면은 Chromium','macOS WebKit에서 원본 설정 화면과 Pretendard, Manrope 글꼴을 사용합니다.','The original settings interface runs in WebKit with Pretendard and Manrope.'],
    ['Windows 11','시스템에서 투명도 줄이기를 켜면 단색 배경을 사용합니다.','Reduce Transparency uses an opaque background.']
  ];
  for (const p of document.querySelectorAll('#Help p')) {
    const item=replacements.find(r=>p.textContent.startsWith(r[0]));
    if(item)p.textContent=tr(item[1],item[2]);
  }
  document.querySelector('label[for=WindowsBrightnessEnabled]').textContent='macOS 밝기 및 키보드 밝기 키 연동';
  tr('화면 기록이 허용되어 있습니다.','Screen Recording is authorized.');
  tr('이 설정은 MonitorShade 창을 닫아도 유지됩니다.','This setting stays active when MonitorShade closes.');
  tr('Dock에서 두 모니터의 신호를 기다리는 중입니다.','Waiting for both display signals from the dock.');
  tr('두 모니터가 연결되어 있습니다.','Both monitors are connected.');
  tr('화면 기록 권한을 확인하세요.','Check Screen Recording permission.');
  tr('설정을 저장할 수 없습니다.','Could not save settings.');
  const style=document.createElement('style');
  style.textContent='body.windows-font{font-family:"Apple SD Gothic Neo",sans-serif} #M4Compatibility{flex-shrink:0;border-radius:5px!important}#captureRow[hidden]{display:none!important}select{appearance:none;-webkit-appearance:none} .setting-row .sub-label{line-height:1.45} input[type=range],.switch,.monitor-linked input{-webkit-appearance:none}body{-webkit-user-select:none}input,pre{-webkit-user-select:text} #main{overflow-x:hidden}';
  document.head.append(style);
  let receive;
  window.chrome = {webview:{
    addEventListener:(name,fn)=>{if(name==='message')receive=fn;},
    postMessage:m=>window.webkit.messageHandlers.monitor.postMessage(m)
  }};
  const knots = [0,5,9,14,17,20,24];
  const stops = [
    '18212f 232e3f 2a384a 405168 354962 a5c5ec bac6d7 24384e',
    '39414b 464d56 50555e 74757d 5b6571 d0c6c2 c6c5c2 b48c7c',
    'fcf8f2 fffaf4 ffffff d9ccbf e5d8c9 ba703e 736456 f7caa4',
    'eef0e9 f5f6ef fafbf6 c8cdbf d3dac8 64815d 596754 c7d9bd',
    'd1c8b6 e2d8c6 ece1ce afa58f b5b49a 736746 5a584a dfb494',
    '252723 30332c 383c32 4a5041 414936 c6e4a2 b6bdad 343e2b'
  ];
  const rgb=s=>s.match(/../g).map(c=>parseInt(c,16));
  const mix=(a,b,t)=>a.map((v,i)=>Math.round(v+(b[i]-v)*t));
  function palette(hour) {
    const i=knots.findIndex(k=>k>hour)-1,u=(hour-knots[i])/(knots[i+1]-knots[i]);
    const c=stops[i].split(' ').map((a,j)=>mix(rgb(a),rgb(stops[(i+1)%6].split(' ')[j]),u*u*(3-2*u)));
    const lum=a=>a.reduce((sum,v,j)=>sum+[.2126,.7152,.0722][j]*(v/255<=.04045?v/3294.6:((v/255+.055)/1.055)**2.4),0);
    const contrast=(a,b)=>(Math.max(lum(a),lum(b))+.05)/(Math.min(lum(a),lum(b))+.05);
    const min=a=>Math.min(contrast(a,c[0]),contrast(a,c[1]));
    let dark=rgb('22271f'),light=rgb('fbfaf4');
    if(Math.max(min(dark),min(light))<4.6){
      dark=rgb('000000');light=rgb('ffffff');
      const panel=c[1],raised=c[2];
      for(let n=1;n<=100 && Math.max(min(dark),min(light))<4.5;n++){c[1]=mix(panel,c[0],n/100);c[2]=mix(raised,c[0],n/100);}
    }
    const white=min(dark)>min(light),text=white?dark:light;
    const adjust=(a,ok)=>{for(let n=0;n<=100;n++){const v=mix(a,text,n/100);if(ok(v))return v;}return text;};
    c[6]=adjust(c[6],v=>min(v)>=4.6);c[5]=adjust(c[5],v=>contrast(v,c[1])>=3);
    return Object.assign(Object.fromEntries(['background','panel','raised','line','soft','accent','muted','aura'].map((k,j)=>[k,c[j].join(',')])),
      {light:white,text:text.join(','),ink:(contrast(dark,c[5])>contrast(light,c[5])?dark:light).join(',')});
  }
  window.macUpdate=state=>{
    state.palette=palette(state.hour);
    if(state.preview && !$('previewStyle')){
      const test=document.createElement('style');
      test.id='previewStyle';test.textContent='*,*:before,*:after{transition:none!important;animation:none!important}html{background:rgb(var(--background))}';
      document.head.append(test);
    }
    state.translations=Object.assign(state.translations||{},extra);
    state.licenses ??= window.monitorShadeState?.licenses;
    receive({data:{state}});
    $('captureRow').hidden=state.fields.Detection.value!==0;
    const cards=document.querySelectorAll('#monitorCards .monitor-card');
    state.monitors.forEach((m,i)=>{if(m.builtin && cards[i])cards[i].querySelector('.ddc-label').textContent=state.language==='EN'?'Built-in display':'내장 화면';});
    if(state.error)receive({data:{error:state.error}});
  };
})();

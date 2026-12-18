'use strict';
// Draw once per device / orientation. Only the glass tint changes while dimming.
// Project the lid, keyboard and base onto separate planes in the same view.
window.displayIllustration = (() => {
  let counter = 0;
  const gradient = (id, colors, axis = 'x2="0" y2="1"') =>
    `<linearGradient id="${id}" ${axis}>${colors.map((color,i) =>
      `<stop offset="${i/(colors.length-1)}" stop-color="${color}"/>`).join('')}</linearGradient>`;
  const definitions = () => `<defs>
    ${gradient('rim',['#fffef9','#d7dce2','#81858c','#eef0f4','#fefefe','#a5a7af'],'x2="1" y2=".45"')}
    ${gradient('edge',['#848891','#464951','#91959b','#565960','#42454e'])}
    ${gradient('lip',['#686b76','#d6d9df','#a9adb4','#878b92','#757983','#a5a6af','#e2e3e5','#868891'],'x2="1" y2="0"')}
    ${gradient('aluminium',['#8a8f99','#ccced5','#e9eaf0','#c3c6cc','#e5e6ea'],'x2=".38" y2="1"')}
    ${gradient('foot',['#5f626a','#888c95','#b0b4be','#d9dce2','#ebedf1'])}
    ${gradient('body',['#30343c','#12141a','#20222b','#0d1017'],'x2="1" y2=".35"')}
    ${gradient('sky',['#285ba4','#65bccc','#efeebc','#ffb279','#ff8463'],'x2=".55" y2="1"')}
    ${gradient('sunset',['#fff1d4','#fbbb8b','#ec7869','#a94173','#563965'],'x2=".5" y2="1"')}
    ${gradient('jade',['#e0f9c7','#73d6b6','#3196a3','#126577','#213562'],'x2=".1" y2="1"')}
    ${gradient('cobalt',['#468eb4','#2c5792','#273477','#121d4a'],'x2=".16" y2="1"')}
    ${gradient('crest',['#fff9d9','#f9c591','#f68775','#d65d84','#834798'],'x2=".45" y2="1"')}
    ${gradient('reef',['#a7f0dc','#50c3c6','#3476ad','#38529d','#25255a'],'x2=".35" y2="1"')}
    <radialGradient id="light"><stop stop-color="#fff8d8"/><stop offset="1" stop-color="#fff3ce" stop-opacity="0"/></radialGradient>
    <linearGradient id="glint" x2=".95" y2=".3"><stop stop-color="#fff" stop-opacity=".2"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></linearGradient>
    <radialGradient id="shadow"><stop stop-color="#10111a" stop-opacity=".45"/><stop offset=".55" stop-color="#11131e" stop-opacity=".22"/><stop offset="1" stop-color="#15161d" stop-opacity="0"/></radialGradient>
    <pattern id="mesh" width="2" height="2" patternUnits="userSpaceOnUse"><circle cx=".8" cy=".8" r=".6" fill="#545964"/></pattern>
  </defs>`;

  // The same continuous landscape is cropped by each screen, including portrait.
  function glass(x,y,w,h,notch = false) {
    const wide = Math.max(w,h*1.5);
    const dx = (w-wide)*.62;
    return `<defs><clipPath id="display"><rect width="${w}" height="${h}" rx="${notch?7:2}"/></clipPath></defs>
      <g transform="translate(${x} ${y})" clip-path="url(#display)">
        <g transform="translate(${dx} 0) scale(${wide/400} ${h/245})">
          <path fill="url(#sky)" d="M0 0H400V245H0Z"/>
          <ellipse cx="189" cy="106" rx="157" ry="130" fill="url(#light)"/>
          <path fill="url(#sunset)" d="M-4 38C76 35 108 124 227 127S340 70 405 67V250H-4Z"/>
          <path fill="url(#jade)" d="M-2 10C97 104 175 28 257 72S332 145 403 113V250H-2Z"/>
          <path fill="url(#cobalt)" d="M-3 65C83 151 100 35 223 107S357 160 404 146V250H-3Z"/>
          <path fill="url(#crest)" d="M403 -10C352 -7 328 22 299 66 244 149 203 110 146 153S65 210 -3 187V250H403Z"/>
          <path fill="url(#sunset)" d="M404 47C356 42 317 65 294 104 257 167 123 110 98 249H404Z"/>
          <path fill="url(#reef)" d="M-3 97C75 102 75 213 189 169 311 122 308 74 403 82V249H-3Z"/>
          <path fill="url(#cobalt)" d="M-3 133C147 278 236 98 403 120V249H-3Z"/>
          <path fill="url(#jade)" d="M-4 143C82 247 168 267 281 177 325 142 375 139 405 145V249H-4Z"/>
          <path fill="url(#reef)" d="M139 246C216 250 302 169 402 182V248Z"/>
        </g>
        <rect width="${w}" height="${h}" fill="#030e26" class="device-shade"/>
        <path d="M0 0H${w*.78}L${w*.16} ${h}H0Z" fill="url(#glint)"/>
        ${notch?`<path transform="translate(${w/2} 0)" fill="#0b0d12" d="M-25 0H25Q22 0 22 3V6Q22 10 18 10H-18Q-22 10-22 6V3Q-22 0-25 0Z"/><circle cx="${w/2}" cy="4.3" r="1.6" fill="#232c3e"/>`:''}
      </g>`;
  }

  function keyboard() {
    const rows = [[1,1],[1,1.8],[1.55,1.25],[1.82,1.98],[2.25,2.55]];
    let keys = '';
    rows.forEach(([left,right],i) => {
      const n=[12,12,11,10,9][i], unit=284/(n+left+right);
      let x=36;
      for (const width of [left,...Array(n).fill(1),right]) {
        keys+=`<rect x="${x.toFixed(1)}" y="${19+25*i}" width="${(unit*width-2).toFixed(1)}" height="${i?22:19}" rx="3"/>`;
        x+=unit*width;
      }
    });
    let x=36;
    for (const width of [21,21,21,26,103,25,22,22,23]) {
      keys+=`<rect x="${x}" y="144" width="${width-2}" height="22" rx="3"/>`;
      x+=width;
    }
    return `<rect x="33" y="14" width="289" height="156" rx="6" fill="#0e1015"/>
    <g fill="#25272f" stroke="#50535b" stroke-width=".9">${keys}</g>
    <g fill="url(#mesh)"><rect x="10" y="17" width="18" height="151"/><rect x="328" y="17" width="18" height="151"/></g>
    <rect x="105" y="176" width="148" height="86" rx="7" fill="#d9dce055" stroke="#878a95" stroke-width="1.4"/>`;
  }
  function notebook(mac) {
    return `<svg viewBox="0 0 490 356">
      <ellipse transform="rotate(5 235 292)" cx="235" cy="292" rx="235" ry="42" fill="url(#shadow)"/>
      <ellipse transform="rotate(6 220 300)" cx="220" cy="300" rx="206" ry="23" fill="url(#shadow)"/>
      <g transform="matrix(1 .102 -.065 1 110 9)">
        <rect x="3.7" width="358" height="220" rx="12" fill="url(#edge)"/>
        <rect x="1" y="-.7" width="358" height="220" rx="12" fill="url(#rim)"/>
        <rect width="358" height="220" rx="12" fill="#18191c" stroke="#989ba0" stroke-width="1"/>
        <rect x="2" y="1.5" width="354" height="217" rx="10" fill="#0b0d12"/>
        ${glass(6,6,346,204,mac)}
      </g>
      <path fill="url(#edge)" d="M453 264L457 262V270Q457 273 451 278L383 330Q379 333 371 333V320Z"/>
      <path fill="url(#lip)" d="M17 284L379 320V330Q377 334 369 333L27 298Q17 297 17 287Z"/>
      <g transform="matrix(1 .102 -.295 .21 96 228)">
        <rect width="357" height="270" rx="8" fill="url(#aluminium)" stroke="#f5f6fb" stroke-width="1.6"/>
        <rect x="34" width="288" height="9" rx="3" fill="#20232b"/>
        ${keyboard()}
      </g>
      <path d="M21 285L372 321Q376 322 380 319L454 265" fill="none" stroke="#fff" stroke-opacity=".85" stroke-width="1.2"/>
      <path fill="#505561" d="M160 299L234 307Q231 311 225 311L166 305Q161 304 160 299Z"/>
      <path fill="#242731" d="M422 292L437 281V284L422 295ZM442 278L450 272V276L442 282ZM408 303L415 298V301L408 306Z"/>
    </svg>`;
  }
  function desktop(portrait) {
    const [w,h,base,mid]=portrait?[201,344,413,150]:[422,246,328,250];
    return `<svg viewBox="0 0 ${mid*2} ${base+34}">
      <g transform="translate(${mid} ${base})">
        <ellipse cx="0" cy="3" rx="${mid*.91}" ry="22" fill="url(#shadow)"/>
        <ellipse cx="-4" cy="6" rx="98" ry="13" fill="url(#shadow)"/>
        <path fill="url(#edge)" d="M-94 -5L87 -12V-6L65 12Q62 15 56 15L-92 1Z"/>
        <path fill="url(#rim)" stroke="#babdc4" stroke-width=".8" d="M-94 -5L-68 -26L88 -12L63 9Z"/>
        <path fill="url(#foot)" d="M-40 -94L32 -87L28 -32Q28 -19 4 -9L-67 -15Q-44 -24 -44 -37Z"/>
        <path fill="url(#edge)" d="M31 -79L37 -79L33 -31Q32 -17 5 -9Q27 -21 27 -34Z"/>
      </g>
      <g transform="translate(${mid-w/2-6} 10) skewY(5.2)">
        <rect x="8" y="-1" width="${w}" height="${h}" rx="10" fill="url(#edge)"/>
        <rect x="3" y="-1" width="${w}" height="${h}" rx="10" fill="url(#rim)"/>
        <rect width="${w}" height="${h}" rx="10" fill="url(#body)" stroke="#595d65" stroke-width="1.4"/>
        ${glass(7,7,w-14,h-17)}
        <circle cx="${w-17}" cy="${h-5}" r="1.3" fill="#c4ffff"/>
      </g>
    </svg>`;
  }

  function render(card,m) {
    const kind=m.laptop ? (window.macUpdate?'macbook':'notebook') : m.height>m.width?'portrait':'monitor';
    let art=card.querySelector('.device-art');
    if (!art) {
      art=document.createElement('div');
      art.className='device-art';
      art.setAttribute('aria-hidden','true');
      card.querySelector('.monitor-heading').after(art);
    }
    if (art.dataset.kind!==kind) {
      const prefix='display'+(++counter)+'-';
      const svg=m.laptop ? notebook(kind==='macbook') : desktop(kind==='portrait');
      // Only locally generated constant shapes enter the SVG. Namespace the paint
      // servers so that removing one monitor cannot break another monitor's art.
      art.innerHTML=svg.replace('>', '>'+definitions())
        .replaceAll('id="','id="'+prefix).replaceAll('url(#','url(#'+prefix);
      art.dataset.kind=kind;
    }
    const level=m.supported ? Math.max(0,Math.min(100,m.percent)) : 62;
    art.style.setProperty('--shade',String(.63*(1-Math.sqrt(level/100))));
  }
  return render;
})();

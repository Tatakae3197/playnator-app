// Chrome e Safari de um Mac abrindo o convite de um PC com Windows em outra rede.
const { spawn, execSync } = require('child_process'), fs = require('fs'), [, , qual, url] = process.argv, dorme = x => new Promise(r => setTimeout(r, x));
const amostra = `const v=document.getElementById('v'),q=v.getVideoPlaybackQuality?.()||{};let f=0;for(let i=0;i<v.buffered.length;i++)f=v.buffered.end(i);return JSON.stringify({t:+v.currentTime.toFixed(2),alvo:+alvo().toFixed(2),pausa:v.paused,frente:+(f-v.currentTime).toFixed(1),quadros:q.totalVideoFrames,perdidos:q.droppedVideoFrames,tam:v.videoWidth+'x'+v.videoHeight,car:carregando,sug:!document.getElementById('sug').hidden,av:document.getElementById('av').textContent.slice(0,60),erro:v.error&&v.error.message,modo:videoOk,som})`;
const pronto = `const i=document.getElementById('ir');return document.getElementById('sub').className==='err'||!i.hidden&&!i.disabled`;
const apoio = `const M=window.ManagedMediaSource||window.MediaSource,o={};for(const c of ['video/mp4; codecs="hvc1.2.4.L153.B0"','video/mp4; codecs="avc1.640028"','video/mp4; codecs="av01.0.13M.10"','audio/mp4; codecs="flac"','audio/mp4; codecs="opus"','audio/mp4; codecs="mp4a.40.2"'])o[c.split('"')[1]]=M.isTypeSupported(c);o.gerenciado=!!window.ManagedMediaSource;o.hdr=matchMedia('(dynamic-range: high)').matches;return JSON.stringify(o)`;
const textos = `return document.getElementById('sub').textContent+' | '+document.getElementById('med').textContent`;
async function roteiro(js, clicar, foto) {
  await js(`document.getElementById('nome').value='${qual}';document.getElementById('bate').click();return 1`);
  for (let i = 0; i < 80 && !await js(pronto); i++) await dorme(1000);
  console.log(qual, await js(apoio)); console.log(qual, await js(textos));
  await js(`document.getElementById('eq').value='0';return 1`);
  await clicar('#ir'); for (let i = 0; i < 40 && JSON.parse(await js(amostra)).car; i++) await dorme(500);
  await clicar('#pp'); let u;
  for (let i = 0; i < 12; i++) { await dorme(2500); console.log(qual, u = await js(amostra)) }
  await foto(); await clicar('#pp'); await dorme(1500); console.log(qual, 'pausa', await js(amostra));
  await clicar('#p10'); await dorme(6000); console.log(qual, 'pulo', await js(amostra));
  console.log(qual, await js(`return document.getElementById('st').textContent`));
}
(async () => {
  if (qual === 'Chrome') {
    const p = require('puppeteer-core'), b = await p.launch({ executablePath: '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', headless: false, defaultViewport: null, args: ['--window-size=1400,900'] }), g = await b.newPage();
    g.on('console', m => console.log('pagina:', m.text())); g.on('pageerror', e => console.log('ERRO DA PAGINA', e.stack)); await g.goto(url);
    await roteiro(s => g.evaluate(s.replace(/^/, '(()=>{') + '})()'), async s => { await g.mouse.move(500 + Math.random() * 50, 400); await dorme(200); await g.click(s) }, async () => { await g.mouse.move(520, 420); await g.screenshot({ path: 'chrome.jpg', type: 'jpeg', quality: 60 }) });
    await b.close();
  } else {
    const d = spawn('safaridriver', ['-p', '4455'], { stdio: 'inherit' }); await dorme(3000);
    const w = async (m, c, b) => { const r = await (await fetch('http://127.0.0.1:4455' + c, { method: m, body: b && JSON.stringify(b) })).json(); if (r.value?.error) throw new Error(JSON.stringify(r.value).slice(0, 300)); return r.value };
    const s = '/session/' + (await w('POST', '/session', { capabilities: { alwaysMatch: { browserName: 'safari' } } })).sessionId;
    try {
      await w('POST', s + '/url', { url }); const js = x => w('POST', s + '/execute/sync', { script: x, args: [] });
      await js(`window.erros=[];addEventListener('error',e=>erros.push(e.message));return 1`);
      await roteiro(js, async c => { await js(`mostra();return 1`); await dorme(300); const e = Object.values(await w('POST', s + '/element', { using: 'css selector', value: c }))[0]; await w('POST', `${s}/element/${e}/click`, {}) }, async () => fs.writeFileSync('safari.png', Buffer.from(await w('GET', s + '/screenshot'), 'base64')));
      console.log(await js('return JSON.stringify(erros)'));
    } finally { await w('DELETE', s).catch(() => { }); d.kill() }
  }
})().catch(e => { console.log(qual, 'FALHOU', e.stack); process.exit(1) }).then(() => process.exit(0));

// O convite no Safari de um iPhone simulado: controles, tela cheia deitada e o player do próprio iPhone.
const { spawn, execSync } = require('child_process'), [, , udid] = process.argv, dorme = x => new Promise(r => setTimeout(r, x));
(async () => {
  const url = await require('./falso.cjs')(8123), pc = async () => JSON.stringify(await (await fetch(url + 'pedidos')).json());
  const d = spawn('safaridriver', ['-p', '4455'], { stdio: 'inherit' }); for (let i = 0; i < 40; i++) { await dorme(1000); if (await fetch('http://127.0.0.1:4455/status').then(() => true, () => false)) break }
  const w = async (m, c, b) => { const r = await (await fetch('http://127.0.0.1:4455' + c, { method: m, body: b && JSON.stringify(b) })).json(); if (r.value?.error) throw new Error(JSON.stringify(r.value).slice(0, 300)); return r.value };
  // O Safari do simulador às vezes demora mais do que o tempo que o safaridriver espera.
  execSync(`xcrun simctl openurl ${udid} http://127.0.0.1:4455/status`); await dorme(15000);
  const abre = async (vez = 1) => { try { return await w('POST', '/session', { capabilities: { alwaysMatch: { browserName: 'safari', platformName: 'iOS', 'safari:useSimulator': true, 'safari:deviceUDID': udid } } }) } catch (x) { console.log('sessão', vez, x.message.slice(0, 160)); if (vez > 3) throw x; await dorme(5000); return abre(vez + 1) } };
  const s = '/session/' + (await abre()).sessionId;
  const js = x => w('POST', s + '/execute/sync', { script: x, args: [] }); let n = 0; const foto = x => execSync(`xcrun simctl io ${udid} screenshot i${++n}-${x}.png`, { stdio: 'ignore' });
  const e = () => js(`const v=document.getElementById('v');return JSON.stringify({t:+v.currentTime.toFixed(2),alvo:and&&+alvo().toFixed(2),host:and&&and.pausado?'parado':'tocando',video:v.paused?'parado':'tocando',car:carregando,classe:document.getElementById('j').className,tam:v.videoWidth+'x'+v.videoHeight,nativo:!!v.webkitDisplayingFullscreen,tela:[innerWidth,innerHeight],modo:videoOk,som,erro:v.error&&v.error.message,av:document.getElementById('av').textContent})`);
  const toca = async c => { await js(`mostra();return 1`); await dorme(250); const [x, y] = JSON.parse(await js(`const r=document.querySelector('${c}').getBoundingClientRect();return JSON.stringify([Math.round(r.x+r.width/2),Math.round(r.y+r.height/2)])`));
    await w('POST', s + '/actions', { actions: [{ type: 'pointer', id: 'dedo', parameters: { pointerType: 'touch' }, actions: [{ type: 'pointerMove', duration: 0, x, y }, { type: 'pointerDown', button: 0 }, { type: 'pause', duration: 60 }, { type: 'pointerUp', button: 0 }] }] }); await w('DELETE', s + '/actions'); await dorme(300) };
  try {
    await w('POST', s + '/url', { url }); await js(`window.erros=[];window.ev=[];for(const x of ['pointerdown','pointerup','pointercancel','touchend','click'])addEventListener(x,e=>ev.push(x+' '+(e.target.id||e.target.tagName)+' '+(performance.now()|0)),true);addEventListener('error',e=>erros.push(e.message+e.lineno));return 1`);
    await js(`document.getElementById('bate').click();return 1`);
    for (let i = 0; i < 70 && !await js(`const i=document.getElementById('ir');return document.getElementById('sub').className==='err'||!i.hidden&&!i.disabled`); i++) await dorme(1000);
    console.log(await js(`return document.getElementById('sub').textContent+' | '+document.getElementById('med').textContent+' | toque '+toque+' | tela cheia '+podeReal`)); foto('entrada');
    await js(`document.getElementById('eq').value='0';return 1`);
    await toca('#ir'); for (let i = 0; i < 40 && JSON.parse(await e()).car; i++) await dorme(500); console.log('aberto', await e());
    await toca('#mp'); await dorme(4000); console.log('tocando', await e()); await js('mostra();return 1'); await dorme(300); foto('em-pe');
    await toca('#mf'); await dorme(1000); console.log('deitado', await e()); await js('mostra();return 1'); await dorme(300); foto('deitado');
    await toca('#mv'); await dorme(1500); console.log('tocando depois de voltar 10', await e()); await toca('#mp'); await dorme(2500); console.log('pausado', await e()); await toca('#mp'); await dorme(2500); console.log('tocando', await e());
    await js(`document.getElementById('v').webkitEnterFullscreen();return 1`).catch(x => console.log('entrar', x.message)); await dorme(3000); console.log('player do iPhone', await e()); foto('nativo');
    await js(`document.getElementById('v').pause();return 1`); for (let i = 0; i < 4; i++) { await dorme(1000); console.log('pausa nele', await e()) }
    await js(`document.getElementById('v').play();return 1`); for (let i = 0; i < 4; i++) { await dorme(1000); console.log('play nele', await e()) }
    await js(`document.getElementById('v').webkitExitFullscreen();return 1`); await dorme(3000); console.log('fechou', await e()); foto('fim');
    console.log('PC', await pc()); console.log('caminho', await js(`return 'reserva '+reserva+', '+vel.toFixed(1)+' Mbps, ida '+(ida*1e3).toFixed(0)+' ms'`)); console.log('erros eventos', await js('return JSON.stringify(ev)')); console.log('erros', await js('return JSON.stringify(erros)'));
  } catch (x) { console.log('FALHOU', x.message); foto('erro') } finally { await w('DELETE', s).catch(() => { }); d.kill() }
  process.exit(0);
})().catch(x => { console.log('FALHOU', x.stack); process.exit(1) });

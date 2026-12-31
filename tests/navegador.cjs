// Abre o convite num Chrome de verdade e confere imagem, pausa, pulo e troca de filme.
const p = require('puppeteer-core'), fs = require('fs'), [, , url, pasta, outro] = process.argv, dorme = x => new Promise(r => setTimeout(r, x));
const host = () => { for (let i = 0; i < 50; i++) { const [q, t, z] = fs.readFileSync(pasta + '/relogio.txt', 'utf8').split(';'); if (z !== undefined) return { t: z === '1' ? +t : +t + (Date.now() - q) / 1000, parado: z === '1' }; Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 10) } };
(async () => {
  const b = await p.launch({ executablePath: process.env.CHROME || 'C:/Program Files/Google/Chrome/Application/chrome.exe', headless: true, args: [...process.env.CHROME ? ['--no-sandbox'] : [], '--autoplay-policy=no-user-gesture-required'], defaultViewport: { width: 1280, height: 720 } });
  const g = await b.newPage(); let n = 0;
  // RESERVA=1: sem ligação direta, como no 4G. Tudo passa pelo servidor do meio, o de verdade.
  const reserva = !!process.env.RESERVA; if (reserva) await g.evaluateOnNewDocument(() => { window.RTCPeerConnection = class { constructor() { throw new Error('bloqueado') } } });
  g.on('console', m => console.log('pagina:', m.text())); g.on('pageerror', e => console.log('ERRO DA PAGINA', e.stack || e.message));
  const foto = x => g.screenshot({ path: `${reserva ? 'r' : 'n'}${++n}-${x}.jpg`, type: 'jpeg', quality: 70 });
  const estado = () => g.evaluate(() => { const v = document.getElementById('v'); return { t: v.currentTime, parado: v.paused, w: v.videoWidth, h: v.videoHeight, st: document.getElementById('st').textContent, sub: document.getElementById('sub').textContent, med: document.getElementById('med').textContent, leg: document.getElementById('leg').textContent, erro: v.error && v.error.message, buf: v.buffered.length ? [v.buffered.start(0), v.buffered.end(v.buffered.length - 1)] : [], som: v.webkitAudioDecodedByteCount } });
  const espera = async (f, oque, s = 45) => { for (let i = 0; i < s * 5; i++) { if (await f(await estado(), host())) return; await dorme(200) } throw new Error('Demorou demais: ' + oque + ' ' + JSON.stringify([await estado(), host()])) };
  const compara = async (nome, lim) => { const e = await estado(), h = host(), d = e.t - h.t; console.log(nome, d.toFixed(3), JSON.stringify(e)); if (Math.abs(d) > lim) throw new Error(nome + ' fora do ponto') };
  const junto = async () => { for (let i = 0, n = 0; i < 60 && n < 4; i++) { n = Math.abs((await estado()).t - host().t) < .6 ? n + 1 : 0; await dorme(400) } };
  let ok = false;
  try {
    await g.goto(url, { waitUntil: 'domcontentloaded' });
    await g.waitForSelector('#bate:not([hidden])', { timeout: 60000 }); await g.evaluate(() => document.getElementById('nome').value = 'Navegador'); await foto('porta'); await g.click('#bate');
    await g.waitForFunction(() => { const i = document.getElementById('ir'); return !i.hidden && !i.disabled || document.getElementById('sub').className === 'err' }, { timeout: 60000 });
    console.log(JSON.stringify(await estado())); await foto('entrada');
    await g.click('#ir');
    await espera(e => e.w > 0 && e.buf.length, 'a imagem aparecer'); await dorme(2500); await compara('pausado', .15);
    await g.click('#pp'); await espera((e, h) => !h.parado && !e.parado, 'tocar nos dois'); await dorme(7000); await junto(); await compara('tocando', 1);
    await g.mouse.move(300, 300); await foto('tocando');
    await g.click('#pp'); await espera((e, h) => h.parado && e.parado, 'pausar nos dois'); await dorme(2000); await compara('pausa', .15);
    await g.click('#m10'); await dorme(5000); await compara('pulo', .15);
    fs.writeFileSync(pasta + '/abrir.txt', outro);
    await dorme(7000); await espera((e, h) => h.parado && e.parado && Math.abs(e.t - h.t) < .15, 'o outro filme'); await g.click('#pp'); await espera((e, h) => !h.parado && !e.parado, 'tocar o outro'); await dorme(7000); await junto(); await compara('sem conversao', 1); await g.mouse.move(310, 310); await foto('original');
    const e = await estado(); if (/convertido/.test(e.st)) throw new Error('O H.264 deveria ir sem conversão'); if (!e.som) throw new Error('Sem som');
    if (reserva !== await g.evaluate(() => reserva)) throw new Error('Foi pelo caminho errado');
    ok = true;
  } catch (e) { console.log('FALHOU', e.message); await foto('erro').catch(() => { }) }
  await b.close(); console.log(ok ? 'NAVEGADOR OK' : 'NAVEGADOR FALHOU'); process.exit(ok ? 0 : 1);
})();

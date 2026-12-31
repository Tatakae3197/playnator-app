// O convite aberto num celular: toques, tela cheia deitada e o player do próprio iPhone, imitado aqui.
const p = require('puppeteer-core'), fs = require('fs'), [, , url, pasta] = process.argv, dorme = x => new Promise(r => setTimeout(r, x));
const host = () => { for (let i = 0; i < 50; i++) { const [q, t, z] = fs.readFileSync(pasta + '/relogio.txt', 'utf8').split(';'); if (z !== undefined) return { t: z === '1' ? +t : +t + (Date.now() - q) / 1000, parado: z === '1' }; Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 10) } };
(async () => {
  const b = await p.launch({ executablePath: process.env.CHROME || 'C:/Program Files/Google/Chrome/Application/chrome.exe', headless: true, args: [...process.env.CHROME ? ['--no-sandbox'] : [], '--autoplay-policy=no-user-gesture-required'] });
  const g = await b.newPage(); let n = 0, erros = 0;
  await g.setViewport({ width: 393, height: 695, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
  // iPhone: a página não pode ocupar a tela toda, e o vídeo tem um player próprio.
  await g.evaluateOnNewDocument(() => { delete Element.prototype.requestFullscreen; delete Element.prototype.webkitRequestFullscreen });
  g.on('pageerror', e => { erros++; console.log('ERRO DA PAGINA', e.stack || e.message) });
  const foto = x => g.screenshot({ path: `c${++n}-${x}.jpg`, type: 'jpeg', quality: 70 });
  const e = () => g.evaluate(() => { const v = document.getElementById('v'); return { t: v.currentTime, parado: v.paused, alvo: alvo(), car: carregando, giro: document.getElementById('j').className, w: v.videoWidth, sub: document.getElementById('sub').textContent.slice(0, 30) } });
  const espera = async (f, oque, s = 30) => { for (let i = 0; i < s * 10; i++) { if (await f(await e(), host())) return console.log('ok', oque); await dorme(100) } throw new Error('Demorou demais: ' + oque + ' ' + JSON.stringify([await e(), host()])) };
  const meio = async s => g.evaluate(s => { const r = document.querySelector(s).getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2] }, s);
  const toca = async s => { await g.evaluate(() => { if (tocando) mostra() }); await g.touchscreen.tap(...await meio(s)) };
  const juntos = (x, h) => Math.abs(x.t - h.t) < .6;
  let ok = false;
  try {
    await g.goto(url, { waitUntil: 'domcontentloaded' });
    await g.waitForSelector('#bate:not([hidden])', { timeout: 60000 }); await g.evaluate(() => document.getElementById('nome').value = 'iPhone'); await foto('porta'); await toca('#bate');
    await g.waitForFunction(() => { const i = document.getElementById('ir'); return !i.hidden && !i.disabled || document.getElementById('sub').className === 'err' }, { timeout: 60000 });
    await foto('entrada'); await toca('#ir');
    await espera(x => x.w > 0 && !x.car, 'a imagem aparecer'); if (!host().parado) { await toca('#mp'); await espera((x, h) => h.parado && x.parado, 'parar antes de começar') }
    await toca('#mp'); await espera((x, h) => !h.parado && !x.parado, 'tocar pelo botão'); await dorme(3000); await espera(juntos, 'os dois no mesmo ponto');
    await toca('#mv'); await dorme(100); await foto('em-pe');
    await toca('#mf'); await dorme(400); if (!(await e()).giro.includes('giro')) throw new Error('A tela cheia não deitou o filme'); await toca('#mp'); await espera((x, h) => h.parado && x.parado, 'pausar deitado'); await dorme(500); await foto('deitado');
    // Arrasta a linha do tempo: deitado, ela corre de cima para baixo.
    const r = await g.evaluate(() => { const r = document.getElementById('li').getBoundingClientRect(); return [r.x + r.width / 2, r.y, r.height, ses.duracao] });
    await g.touchscreen.touchStart(r[0], r[1] + r[2] * .1); for (let i = 2; i <= 6; i++) await g.touchscreen.touchMove(r[0], r[1] + r[2] * i / 10); await g.touchscreen.touchEnd();
    await espera((x, h) => Math.abs(h.t - r[3] * .6) < 1.5 && Math.abs(x.t - h.t) < .3, 'arrastar a linha do tempo');
    const y = await g.evaluate(() => innerHeight * .15), antes = host().t; for (let i = 0; i < 3; i++) { await g.touchscreen.tap(150, y); await dorme(130) } await dorme(100); await foto('dois-toques');
    await espera((x, h) => Math.abs(h.t - (antes - 20)) < 1.5, 'três toques voltarem 20 segundos');
    await toca('#mg'); await dorme(400); await foto('opcoes'); await g.touchscreen.tap(...await meio('#ff')); await dorme(300);
    await toca('#mf'); await toca('#mp'); await espera((x, h) => !h.parado && !x.parado, 'tocar de novo'); await espera((x, h) => !h.parado && !x.parado && !x.car && x.t > 26, 'seguir tocando');
    // Player do iPhone: abre, pausa, toca, anda e fecha, como a pessoa faz.
    const nativo = l => g.evaluate(l => { const v = document.getElementById('v'); Object.defineProperty(v, 'webkitDisplayingFullscreen', { value: l, configurable: true }); v.dispatchEvent(new Event(l ? 'webkitbeginfullscreen' : 'webkitendfullscreen')) }, l), v = f => g.evaluate(f => { document.getElementById('v')[f]() }, f);
    await nativo(true); await dorme(600); await v('pause'); await dorme(1200);
    for (let i = 0; i < 15; i++) { const x = await e(); if (!x.parado || i > 5 && !host().parado) throw new Error('O filme voltou sozinho depois da pausa'); await dorme(150) } console.log('ok pausar no player do iPhone fica pausado nos dois');
    await v('play'); await espera((x, h) => !h.parado && !x.parado, 'tocar no player do iPhone'); await dorme(2000);
    for (let i = 0; i < 15; i++) { if ((await e()).parado) throw new Error('O filme parou sozinho'); await dorme(150) }
    await g.evaluate(() => { document.getElementById('v').currentTime = 12 }); await espera((x, h) => Math.abs(h.t - 13) < 3 && juntos(x, h) && !h.parado && !x.parado && !x.car, 'andar no player do iPhone'); await dorme(1500);
    await v('pause'); await nativo(false); await dorme(1500); if (host().parado || (await e()).parado) throw new Error('Fechar o player pausou os outros'); console.log('ok fechar o player do iPhone não pausa ninguém');
    if ((await e()).giro.includes('giro')) throw new Error('Não saiu da tela cheia'); await g.setViewport({ width: 780, height: 360, deviceScaleFactor: 2, isMobile: true, hasTouch: true }); await dorme(500); await toca('#mp'); await dorme(500); await foto('celular-virado');
    if (erros) throw new Error('A página deu erro'); ok = true;
  } catch (x) { console.log('FALHOU', x.message); await foto('erro').catch(() => { }) }
  await b.close(); console.log(ok ? 'CELULAR OK' : 'CELULAR FALHOU'); process.exit(ok ? 0 : 1);
})();

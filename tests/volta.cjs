// A conexão do navegador cai no meio e volta sozinha; depois quem convidou encerra. Uso: node volta.cjs [pasta das fotos]; VIVO=1 testa a transmissão.
const pp = require('puppeteer-core'), pasta = process.argv[2], dorme = x => new Promise(r => setTimeout(r, x));
(async () => {
  const url = await require('./falso.cjs')(+process.env.PORTA_HTTP || 0), vivo = !!process.env.VIVO, foto = async (g, n) => pasta && g.screenshot({ path: `${pasta}/${n}.png` });
  const b = await pp.launch({ executablePath: process.env.CHROME || '/usr/bin/google-chrome', headless: 'new', args: ['--no-sandbox', '--autoplay-policy=no-user-gesture-required', '--mute-audio'] });
  const g = await b.newPage(); await g.setViewport({ width: 1280, height: 720 }); const erros = []; g.on('pageerror', e => erros.push(e.message)); g.on('console', m => console.log('pagina:', m.text()));
  await g.goto(url); await g.waitForSelector('#bate:not([hidden])', { timeout: 60000 }); await foto(g, 'porta'); await g.click('#bate'); await g.waitForSelector('#ir:not([hidden]):not(:disabled)', { timeout: 60000 }); await dorme(300); await foto(g, 'entrada'); await g.click('#ir'); await dorme(2500); if (!vivo) { await g.keyboard.press(' '); await dorme(3000) }
  const e = () => g.evaluate(() => ({ t: +document.getElementById('v').currentTime.toFixed(2), parado: document.getElementById('v').paused, alvo: and && +alvo().toFixed(2), aviso: document.getElementById('av').style.display === 'block' ? document.getElementById('av').textContent : '', voltando: !!voltando }));
  await g.mouse.move(400, 300); await dorme(300); await foto(g, 'tocando'); await g.click('#op2'); await dorme(300); await foto(g, 'opcoes'); await g.click('#ff'); console.log('antes', JSON.stringify(await e()));
  await g.evaluate(() => { const l = ligar; let n = 0; ligar = async () => { if (n++ < 2) throw new Error('sem internet'); return l() }; pc.cai ? pc.cai() : (pc.close(), caiu()) }); await dorme(1200); await foto(g, 'caiu'); console.log('caiu', JSON.stringify(await e()));
  await dorme(8000); const a = await e(); await dorme(2000); const d = await e(); console.log('voltou', JSON.stringify(a), JSON.stringify(d));
  const pedidos = (await (await fetch(url + 'pedidos')).json()).pedidos; const ok = !d.voltando && !d.parado && d.t > a.t + 1 && (vivo || Math.abs(d.t - d.alvo) < 1) && pedidos.some(p => p.startsWith('voltou'));
  await fetch(url + 'acaba'); await dorme(5000); const fim = await g.evaluate(() => document.getElementById('sub').textContent + '|' + document.getElementById('e').style.display); await foto(g, 'fim'); console.log('fim', fim, 'erros', erros.join());
  console.log('reserva', await g.evaluate(() => reserva), await g.evaluate(() => document.getElementById('st').textContent)); console.log(ok && fim.startsWith('Ana encerrou') && !erros.length ? 'VOLTA OK' : 'VOLTA FALHOU'); process.exit(0);
})();

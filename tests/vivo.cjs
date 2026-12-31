// A página ao vivo num Chrome de verdade. Sem endereço, usa o PC de mentira; com endereço, um Playnator transmitindo.
const pp = require('puppeteer-core'), fs = require('fs'), dorme = x => new Promise(r => setTimeout(r, x)), [, , url, pasta = '/tmp'] = process.argv;
(async () => {
  let alvo = url; if (!alvo) { process.env.VIVO = 1; alvo = await require('./falso.cjs')(0) }
  const exe = process.env.CHROME || ['C:/Program Files/Google/Chrome/Application/chrome.exe', '/usr/bin/google-chrome'].find(fs.existsSync);
  const b = await pp.launch({ executablePath: exe, headless: 'new', args: ['--no-sandbox', '--autoplay-policy=no-user-gesture-required', '--mute-audio'], defaultViewport: { width: 1100, height: 660 } }); const g = await b.newPage(); let ok = false, erros = 0;
  g.on('console', m => console.log('página:', m.text())); g.on('pageerror', e => { erros++; console.log('ERRO', e.message) });
  const e = () => g.evaluate(() => window.estadoVivo?.()), foto = n => g.screenshot({ path: `${pasta}/v-${n}.jpg`, type: 'jpeg', quality: 70 });
  const espera = async (f, o, s = 30) => { for (let i = 0; i < s * 5; i++) { const x = await e().catch(() => null); if (x && f(x)) { console.log('ok', o); return x } await dorme(200) } throw new Error('Demorou demais: ' + o + ' ' + JSON.stringify(await e().catch(() => null))) };
  try {
    await g.goto(alvo, { waitUntil: 'load' }); await g.waitForSelector('#bate:not([hidden])', { timeout: 60000 }); await g.click('#bate'); await g.waitForSelector('#ir:not([hidden]):not(:disabled)', { timeout: 60000 }); await foto('entrada'); await g.click('#ir');
    await espera(x => x.w > 0 && x.t > 1, 'a imagem aparecer'); await dorme(6000);
    const a = await e(), t0 = Date.now(); let pior = 0, soma = 0; for (let i = 0; i < 50; i++) { const x = await e(); pior = Math.max(pior, x.fim - x.t); soma += x.fim - x.t; await dorme(200) } const c = await e(), s = (Date.now() - t0) / 1000;
    console.log(`andou ${((c.t - a.t) / s).toFixed(3)}x, guardado em média ${(soma / 50).toFixed(2)} s, no máximo ${pior.toFixed(2)}, ${((c.quadros - a.quadros) / s).toFixed(1)} quadros/s, perdidos ${c.perdidos - a.perdidos}, ${c.w}x${c.h}`);
    if (Math.abs((c.t - a.t) / s - 1) > .05) throw new Error('Não acompanhou o ao vivo'); if (soma / 50 > 1.2) throw new Error('Ficou longe do ao vivo');
    await g.mouse.move(300, 300); await foto('tocando');
    if (!url) {
      const q = async x => (await fetch(alvo + x)).text();
      await q('lento?x=0.5'); await dorme(9000); console.log('com a conexão apertada', JSON.stringify(await e())); await q('lento?x=1'); await espera(x => x.q.taxa < 12, 'baixar a qualidade sozinho'); await espera(x => x.t > 2 && x.fim - x.t < 1, 'voltar para o ao vivo'); console.log(await q('aberturas'));
      await q('fecha'); await dorme(6000); await espera(() => true, 'página viva').catch(() => { }); 
    }
    if (erros) throw new Error('A página deu erro'); ok = true;
  } catch (x) { console.log('FALHOU', x.message); await foto('erro').catch(() => { }) }
  await b.close(); console.log(ok ? 'VIVO OK' : 'VIVO FALHOU'); process.exit(ok ? 0 : 1);
})();

// Quanto o servidor do meio aguenta, a cada velocidade, e quanto ele atrasa. Uso: RESERVA=convite node rele.cjs
const pp = require('puppeteer-core'), dorme = x => new Promise(r => setTimeout(r, x));
(async () => {
  const url = await require('./falso.cjs')(+process.env.PORTA_HTTP || 8123);
  const b = await pp.launch({ executablePath: process.env.CHROME || '/usr/bin/google-chrome', headless: 'new', args: ['--no-sandbox'] }), g = await b.newPage();
  g.on('console', m => console.log('pagina:', m.text().slice(0, 300))); g.on('pageerror', e => console.log('ERRO', e.message));
  await g.goto(url); await g.waitForSelector('#bate:not([hidden])', { timeout: 60000 });
  await g.evaluate(() => { testar = async () => { vel = 1; ida = .1 } }); await g.click('#bate');
  await g.waitForFunction(() => ses, { timeout: 90000 }); console.log('ligou', await g.evaluate(() => reserva));
  for (const mb of (process.env.TAXAS || '1,2,4,8,12,280').split(',')) {
    console.log(mb + ' Mbps:', await g.evaluate(async mb => {
      const j = [], idas = []; let n = 0, erro = '', acabou = false; const f = fluxo(`teste?s=12&mbps=${mb}`, x => { n += x.length; f.usou(x.length) }, () => acabou = true, e => { erro = e.message; acabou = true });
      const t0 = performance.now(); (async () => { while (!acabou && performance.now() - t0 < 12000) { const t = performance.now(); await pedir('sessao').catch(() => idas.push(-1)); idas.push(performance.now() - t | 0); await dorme(500) } })();
      let a = 0; while (!acabou && performance.now() - t0 < 14000) { await dorme(1000); j.push(+((n - a) * 8 / 1e6).toFixed(2)); a = n } f.parar(); return JSON.stringify({ porSegundo: j, idas, erro });
    }, mb)); await dorme(3000) }
  await b.close(); process.exit(0);
})().catch(e => { console.log('FALHOU', e.message); process.exit(1) });

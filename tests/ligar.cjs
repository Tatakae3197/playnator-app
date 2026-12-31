// Só confere se um navegador em outra rede consegue ligação direta, e a que velocidade.
const p = require('puppeteer-core'), url = process.argv[2];
(async () => {
  const b = await p.launch({ executablePath: '/usr/bin/google-chrome', headless: true, args: ['--no-sandbox'] }), g = await b.newPage();
  await g.goto(url); await g.waitForSelector('#bate:not([hidden])', { timeout: 60000 }); await g.click('#bate');
  await g.waitForFunction(() => { const i = document.getElementById('ir'); return document.getElementById('sub').className === 'err' || !i.hidden && !i.disabled }, { timeout: 70000 }).catch(e => console.log(e.message));
  console.log(await g.evaluate(async () => { const c = d => (d?.sdp.match(/a=candidate.*/g) || []).map(x => x.split(' ').slice(2, 8).join(' ').replace(/(\d+\.\d+)\.\d+\.\d+/, '$1.x.x')); let par = ''; const s = await pc.getStats(); s.forEach(x => { if (x.type === 'candidate-pair') par += ` ${s.get(x.localCandidateId)?.candidateType}-${s.get(x.remoteCandidateId)?.candidateType}:${x.state}:${x.requestsSent}/${x.responsesReceived}/${x.requestsReceived}` }); return JSON.stringify({ meu: c(pc.localDescription), dele: c(pc.remoteDescription), par, sub: document.getElementById('sub').textContent.slice(0, 60), med: document.getElementById('med').textContent.slice(0, 60) }, null, 1) }));
  await b.close();
})();

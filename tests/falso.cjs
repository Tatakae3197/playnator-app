// Um PC de mentira para testar a página sem rede: as mesmas respostas do Playnator, por HTTP comum.
const dentro = new Set();
const http = require('http'), fs = require('fs'), path = require('path');
// A mesma proteção que o app manda: se a página precisar de algo que ela proíbe, o teste quebra aqui.
const protecao = /Content-Security-Policy: (.*?)\\r\\n/.exec(fs.readFileSync(path.join(__dirname, '../src/Playnator.Core/Junto.cs'), 'utf8'))[1].replace('connect-src', process.env.RESERVA ? 'connect-src http://127.0.0.1:* ws://127.0.0.1:*' : 'connect-src');
// RESERVA=convite: a ligação direta nunca passa, como no 4G, e tudo segue pelo túnel daquele convite.
const semDireto = '<script>delete window.RTCPeerConnection;window.RTCPeerConnection=class{constructor(){throw new Error("bloqueado")}}</script>';
const pagina = fs.readFileSync(path.join(__dirname, '../src/Playnator/Assets/junto.html'), 'utf8'), filme = fs.readFileSync(process.env.FILME || path.join(__dirname, 'media/iphone.mp4'));
const ligacao = `<script>window.RTCPeerConnection=class{iceGatheringState='complete';connectionState='connected';cai(){this.connectionState='failed';for(const c of this.cs)c.readyState='closed';this.vai=async()=>{};this.onconnectionstatechange()}localDescription={sdp:''};cs=[];createDataChannel(n){const c={readyState:'connecting',nome:n,send:m=>this.vai(JSON.parse(m))};this.cs.push(c);return c}async createOffer(){return{}}async setLocalDescription(){}async setRemoteDescription(){setTimeout(()=>{for(const c of this.cs){c.readyState='open';c.onopen()}},50)}close(){}
async vai(m){if(m.parar){this[m.id]=true;return}if(!m.caminho)return;const c=this.cs[/^(web|vivo|teste)/.test(m.caminho)?0:1],manda=(t,b)=>{const x=new Uint8Array(b.length+5);new DataView(x.buffer).setInt32(0,m.id,true);x[4]=t;x.set(b,5);c.onmessage({data:x.buffer})};
try{const r=await fetch(location.pathname.replace(/\\/?$/,'/')+m.caminho,m.corpo?{method:'POST',body:m.corpo}:{});const l=r.body.getReader();for(;;){const{done,value}=await l.read();if(done||this[m.id])break;for(let i=0;i<value.length;i+=16000)manda(0,value.subarray(i,i+16000))}this[m.id]?0:manda(1,new Uint8Array(0))}catch(e){manda(2,new Uint8Array(0))}}};</script>`;
let seq = 1, pausado = true, t = 1.2, em = Date.now(), esperando = null; const pedidos = [], espera = new Set(), agora = () => pausado ? t : t + (Date.now() - em) / 1000;
const muda = (x, p) => { t = x; pausado = p; em = Date.now(); seq++ };
const ses = { protocolo: 1, anfitriao: 'falso', nome: 'Ana', filme: 1, titulo: 'Night Deal (2024)', tamanho: 6e8, duracao: 75, altura: 720, audio: 1, temLegenda: true, legenda: 1, codec: process.env.FILME ? 'h264' : 'hevc', hdr: false, faixas: [{ indice: 1, audio: true, nome: 'Inglês, Dolby 5.1' }], comeco: 0 };
// Transmissão ao vivo de mentira: o ffmpeg faz o papel do transmissor.
const vivo = process.env.VIVO && { ...ses, protocolo: 2, titulo: 'Ao vivo de Ana', tamanho: 0, duracao: 0, codec: '', faixas: null, temLegenda: false, vivo: { quadros: 30, largura: 1280, altura: 720, hdr: false, teto: 21 } };
// PORTA=1: quem convidou demora um pouco para deixar entrar. PORTA=nao: recusa.
let batidas = 0;
let lento = 1, fim = false; const aberturas = [];
const s = http.createServer(async (q, r) => {
  const u = new URL(q.url, 'http://x'), c = u.pathname.slice(3); let corpo = ''; for await (const x of q) corpo += x; const json = x => r.end(JSON.stringify(x));
  if (!c) { r.setHeader('Content-Type', 'text/html'); r.setHeader('Content-Security-Policy', protecao); return r.end(pagina.replace('<script>', (process.env.RESERVA ? semDireto : ligacao) + '<script>').replace('temReserva=false', 'temReserva=' + !!process.env.RESERVA)) }
  if (c === 'vaga') { const nome = u.searchParams.get('quem'), espera = process.env.PORTA && !dentro.has(u.searchParams.get('passe')) && ++batidas < 4; if (espera) return json({ ok: false, motivo: '', espera: true, nome }); if (process.env.PORTA === 'nao') return json({ ok: false, motivo: 'Quem convidou não deixou entrar.' }); dentro.add(u.searchParams.get('passe')); return json({ ok: true, motivo: '', nome }) }
  if (!dentro.has(u.searchParams.get('passe')) && ['sinal', 'sessao', 'andamento', 'pedido', 'legenda', 'teste'].includes(c)) { r.statusCode = 403; return r.end() }
  if (c === 'convite') return r.end('playnator://' + process.env.RESERVA + '/a');
  if (c === 'ponte.js' || c === 'ponte.wasm') { r.setHeader('Content-Type', c === 'ponte.js' ? 'text/javascript' : 'application/wasm'); r.setHeader('Content-Encoding', 'gzip'); return r.end(fs.readFileSync(path.join(__dirname, '../libs/ponte/' + c + '.gz'))) }
  if (c === 'sinal') return json({ sdp: '' }); if (c === 'sessao') return json(vivo || ses); if (c === 'aberturas') return json(aberturas); if (c === 'lento') { lento = +u.searchParams.get('x'); return r.end() } if (c === 'acaba') { fim = true; seq++; return r.end() } if (c === 'fecha') { vivo.filme = 2; return r.end() } if (c === 'pedidos') return json({ pedidos, pausado, t: agora() });
  if (c === 'legenda') return r.end('1\n00:00:00,500 --> 00:01:14,000\nVocê não deveria ter vindo.\nEu sei.\n\n');
  if (c === 'andamento') { const d = +u.searchParams.get('desde'); for (let i = 0; i < 40 && d === seq; i++) await new Promise(k => setTimeout(k, 50)); return json({ seq, filme: 1, pausado, tempo: agora(), legenda: 1, esperando, fim }) }
  if (c === 'pedido') { const p = JSON.parse(corpo); pedidos.push(`${p.acao} ${p.tempo.toFixed(1)}`);
    if (p.acao === 'pausar') { if (esperando) { esperando = null; seq++ } else muda(agora(), true) } if (p.acao === 'tocar') { if (espera.size) { esperando = p.quem; seq++ } else muda(agora(), false) } if (p.acao === 'pular') muda(p.tempo, pausado);
    if (p.acao === 'carregando') { espera.add(p.quem); if (!pausado) { esperando = p.quem; muda(agora(), true) } } if (p.acao === 'pronto') { espera.delete(p.quem); if (esperando) { esperando = null; muda(agora(), false) } else seq++ } return r.end() }
  // O Playnator manda sem fatiar: a resposta acaba quando a ligação fecha.
  if (/^(vivo|teste)/.test(c)) { r.useChunkedEncodingByDefault = false; r.setHeader('Connection', 'close') }
  if (c === 'teste') { const mb = +u.searchParams.get('mbps') || 280, b = Buffer.alloc(mb * 1e6 / 8 * .05 | 0), fim = Date.now() + 1000 * (+u.searchParams.get('s') || 6); let deve = 0, t0 = Date.now(); while (Date.now() < fim && !r.destroyed) { const alvo = (Date.now() - t0) / 1000 * mb * 1e6 / 8; if (deve < alvo) { deve += b.length; if (!r.write(b)) { const antes = Date.now(); await new Promise(k => { r.once('drain', k); r.once('close', k) }); t0 += Date.now() - antes } } else await new Promise(k => setTimeout(k, 10)) } return r.end() }
  if (c.startsWith('vivo/')) {
    aberturas.push(u.search); const p = require('child_process').spawn('ffmpeg', ['-v', 'error', '-re', '-f', 'lavfi', '-i', 'testsrc2=s=640x360:r=30', '-re', '-f', 'lavfi', '-i', 'sine=440:r=48000', '-c:v', 'libx264', '-preset', 'ultrafast', '-tune', 'zerolatency', '-pix_fmt', 'yuv420p', '-g', '300', '-b:v', '4M', '-c:a', 'flac', '-strict', '-2', '-movflags', 'empty_moov+default_base_moof', '-frag_duration', '50000', '-f', 'mp4', 'pipe:1']);
    p.stdout.on('data', async b => { r.write(b); if (lento < 1) { p.stdout.pause(); setTimeout(() => p.stdout.resume(), 400) } }); p.stdout.on('end', () => r.end()); r.on('close', () => p.kill('SIGKILL')); if (vivo.cai) setTimeout(() => p.kill('SIGKILL'), vivo.cai); return }
  if (c.startsWith('web/')) return r.end(filme); r.statusCode = 404; r.end();
});
module.exports = porta => new Promise(k => s.listen(porta, '127.0.0.1', () => k(`http://127.0.0.1:${s.address().port}/a/`)));
if (require.main === module) module.exports(+process.argv[2] || 8123).then(console.log);

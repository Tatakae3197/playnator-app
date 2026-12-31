//! O mesmo túnel que liga dois Playnators, dentro do navegador.
//!
//! O navegador não fura o roteador como o app fura, então aqui tudo passa por um servidor no meio do caminho, o mesmo
//! que o app usa de reserva. Ele só vê dados embaralhados: a conversa é cifrada de ponta a ponta, e quem atende do outro
//! lado é conferido pela chave que está no convite.
use iroh::{
    Endpoint, EndpointAddr, RelayMap, RelayMode, RelayUrl, TransportAddr,
    endpoint::{Connection, RecvStream, SendStream, presets},
};
use iroh_tickets::endpoint::EndpointTicket;
use wasm_bindgen::prelude::*;

/// O que o túnel do app espera ouvir ao abrir cada ligação.
const CONVERSA: &[u8] = b"DUMBPIPEV0";
const OLA: &[u8] = b"hello";

fn erro(e: impl std::fmt::Display) -> JsError {
    JsError::new(&e.to_string())
}

#[wasm_bindgen]
pub struct Ponte {
    ponta: Endpoint,
    destino: EndpointAddr,
}

#[wasm_bindgen]
impl Ponte {
    /// Prepara esta ponta. Ainda não liga ninguém.
    pub async fn preparar(bilhete: String) -> Result<Ponte, JsError> {
        let destino: EndpointAddr = bilhete.parse::<EndpointTicket>().map_err(erro)?.into();
        // O endereço vem com um ponto no fim, que a regra de segurança da página não reconhece.
        let servidores: Vec<RelayUrl> = destino
            .relay_urls()
            .filter_map(|u| u.to_string().replacen("./", "/", 1).parse().ok())
            .collect();
        if servidores.is_empty() {
            return Err(JsError::new("o convite não traz servidor"));
        }
        let destino = EndpointAddr::from_parts(destino.id, servidores.iter().cloned().map(TransportAddr::Relay));
        let ponta = Endpoint::builder(presets::Minimal)
            .relay_mode(RelayMode::Custom(RelayMap::from_iter(servidores)))
            .bind()
            .await
            .map_err(erro)?;
        Ok(Ponte { ponta, destino })
    }

    /// Uma ligação nova com o Playnator, como se fosse uma conexão comum.
    pub async fn abrir(&self) -> Result<Cano, JsError> {
        let conexao = self.ponta.connect(self.destino.clone(), CONVERSA).await.map_err(erro)?;
        let (mut saida, entrada) = conexao.open_bi().await.map_err(erro)?;
        saida.write_all(OLA).await.map_err(erro)?;
        Ok(Cano { conexao, partes: Some((saida, entrada)) })
    }

    /// Desliga tudo.
    pub async fn encerrar(&self) {
        self.ponta.close().await;
    }
}

#[wasm_bindgen]
pub struct Cano {
    conexao: Connection,
    partes: Option<(SendStream, RecvStream)>,
}

#[wasm_bindgen]
impl Cano {
    /// Separa quem fala de quem ouve, para os dois trabalharem ao mesmo tempo. Só na primeira vez.
    pub fn saida(&mut self) -> Result<Saida, JsError> {
        let (s, r) = self.partes.take().ok_or_else(|| JsError::new("já separado"))?;
        Ok(Saida { s, r: Some(r) })
    }

    pub fn fechar(&self) {
        self.conexao.close(0u32.into(), b"");
    }
}

#[wasm_bindgen]
pub struct Saida {
    s: SendStream,
    r: Option<RecvStream>,
}

#[wasm_bindgen]
impl Saida {
    pub fn entrada(&mut self) -> Result<Entrada, JsError> {
        self.r.take().map(|r| Entrada { r }).ok_or_else(|| JsError::new("já separado"))
    }

    pub async fn mandar(&mut self, dados: Vec<u8>) -> Result<(), JsError> {
        self.s.write_all(&dados).await.map_err(erro)
    }
}

#[wasm_bindgen]
pub struct Entrada {
    r: RecvStream,
}

#[wasm_bindgen]
impl Entrada {
    /// O próximo pedaço, ou nada quando o outro lado terminou.
    pub async fn ler(&mut self) -> Result<Option<Vec<u8>>, JsError> {
        // Junta o que já chegou: um aviso ao navegador por pacote pesaria mais do que o vídeo.
        let mut b = vec![0; 1 << 16];
        let n = self.r.read(&mut b).await.map_err(erro)?;
        Ok(n.map(|n| {
            b.truncate(n);
            b
        }))
    }
}

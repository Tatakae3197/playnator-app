using System.Diagnostics;

namespace Playnator.Core;

/// <summary>
/// Dosa o envio pela velocidade que a conexão mostra, como o BBR do Google: descobre a vazão e o menor atraso e
/// manda nesse passo. O controle comum corta pela metade a cada pacote perdido, e perda acontece em toda internet.
/// </summary>
public sealed class Ritmo(Func<double>? relogio = null)
{
    readonly Func<double> _agora = relogio ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
    readonly Lock _trava = new();
    readonly Queue<(long Total, double Quando)> _saidas = new();
    readonly Queue<(double Quando, double Ida)> _idas = new();
    readonly Queue<double> _vazoes = new();
    static readonly double[] Cheia = [1.25, 0.8, 1, 1, 1, 1, 1, 1], Folgada = [1.5, 0.9, 1, 1], Cautela = [1.1, 0.9, 1, 1, 1, 1, 1, 1];
    // Pacotes demorando mais que o normal são fila: a conexão chegou no limite. Sem fila, ainda cabe mais.
    double[] Ciclo => _agora() < _cautelaAte ? Cautela : _fila ? Cheia : Folgada;
    readonly Queue<double> _recentes = new();

    readonly List<string> _notas = [];
    long _enviado, _visto, _marca;
    double _voltou = -9, _cautelaAte, _pico, _buraco = -9;
    int _baixos;
    double _recorde, _recordeEm;
    double _ultimo, _marcaEm = -1, _proximo, _faseEm, _vazao = 1.25e6, _melhor, _segurou;
    double _atraso = 0.1;
    int _fase, _semCrescer;
    bool _arranque = true, _cheio, _fila;

    /// <summary>Bytes por segundo que a conexão entrega.</summary>
    public double Vazao { get { lock (_trava) return _vazao; } }
    /// <summary>Bytes por segundo a mandar agora.</summary>
    public double Passo { get { lock (_trava) return _vazao * Ganho; } }
    /// <summary>Tamanho do próximo pedaço. Em conexão lenta, pedaços grandes esconderiam qualquer melhora.</summary>
    public int Pedaco { get { lock (_trava) return (int)Math.Clamp(_vazao * 0.012, 2048, 16 * 1024); } }
    double Ganho => _arranque ? 1.7 : Ciclo[_fase % Ciclo.Length];
    // Os 60 ms são o tempo até o navegador contar o que chegou.
    double Janela => Math.Max(128 * 1024, (_arranque ? 2.5 : _fila ? 1.2 : 1.6) * _vazao * (_atraso + 0.06));

    /// <summary>Milissegundos até poder mandar o próximo pedaço; 0 libera.</summary>
    public double Espera(int n)
    {
        lock (_trava)
        {
            var t = _agora();
            var falta = _enviado - _visto + n > Janela ? 0.002 : _proximo - t;
            // Se quem segura é o ritmo, a medida da vazão vale; se faltou filme para mandar, não.
            if (falta > 0) _segurou = t;
            return falta > 0 ? falta * 1000 : 0;
        }
    }

    public void Saiu(int n)
    {
        lock (_trava)
        {
            var t = _agora();
            // Um atraso para acordar é recuperado, até 20 ms.
            _proximo = Math.Max(_proximo, t - 0.02) + n / (_vazao * Ganho);
            _enviado += n;
            _saidas.Enqueue((_enviado, t));
        }
    }

    /// <summary>O outro lado conta quanto já recebeu, no relógio dele, e há quanto tempo o último pedaço chegou.</summary>
    public void Chegou(long visto, double quando, double ha)
    {
        lock (_trava)
        {
            var t = _agora();
            if (visto <= _visto || visto > _enviado) return;
            _visto = visto;
            var saiu = -1.0;
            while (_saidas.TryPeek(out var s) && s.Total <= visto) { saiu = s.Quando; _saidas.Dequeue(); }
            if (saiu >= 0) { _recentes.Enqueue(t - saiu - ha); while (_recentes.Count > 7) _recentes.Dequeue(); }
            if (saiu >= 0) _idas.Enqueue((t, Math.Max(0.001, t - saiu - ha)));
            while (_idas.Count > 1 && t - _idas.Peek().Quando > 20) _idas.Dequeue();
            if (_idas.Count > 0) _atraso = _idas.Min(x => x.Ida);

            // A mediana ignora uma demora isolada do computador.
            _fila = _recentes.Count > 4 && _recentes.Order().ElementAt(_recentes.Count / 2) > _atraso * 1.4 + 0.012 + 80000 / _vazao;

            if (_fila && (_arranque || _fase == 0))
            {
                // Chegou ao limite: para de acelerar na hora e esvazia, antes que a fila transborde e perca pacotes.
                if (_arranque && _vazoes.Count > 0 && _marcaEm > 0 && quando > _marcaEm + 0.04) _vazao = Math.Clamp((visto - _marca) / (quando - _marcaEm), _vazao * 0.7, _vazao * Ganho);
                (_arranque, _fase, _faseEm) = (false, 1, t);
            }

            // Um buraco nas chegadas é pacote perdido sendo reenviado. Uma perda de vez em quando é normal; acelerando, é limite.
            if (_ultimo > 0 && quando - _ultimo > Math.Max(0.08, _atraso * 1.5) && (_arranque || _fase == 0))
                (_arranque, _fase, _faseEm, _cautelaAte, _buraco) = (false, 1, t, t + (t - _buraco < 4 ? 10 : 0.5), t); // dois seguidos: é limite mesmo
            _ultimo = quando;

            if (_marcaEm < 0 || quando < _marcaEm) { (_marca, _marcaEm) = (visto, quando); return; }
            var passo = quando - _marcaEm;
            // Uma perda segura a fila e depois solta tudo de uma vez; a janela longa disfarça esse soluço.
            if (passo < Math.Max(_arranque ? 0.12 : 0.3, _atraso)) return;
            var v = (visto - _marca) / passo;
            (_marca, _marcaEm) = (visto, quando);
            _cheio = t - _segurou < 0.1;
            _notas.Add($"{v * 8 / 1e6:0}/{_vazao * 8 / 1e6:0}{(_arranque ? 'a' : (char)('0' + _fase))}{(_fila ? "f" : "")}{(_cheio ? "" : "-")}:{(_enviado - _visto) / 1024}k:{_idas.LastOrDefault().Ida * 1000:0}");
            if (_cheio || v > _vazao)
            {
                v = Math.Min(v, _vazao * Ganho * 1.05); // mais que isso é fila que estava presa e soltou
                // O terceiro maior: um pico isolado não faz o passo ficar acima do que a conexão aguenta.
                for (var i = _arranque || _fase == 0 && v > _vazao * 1.08 ? 3 : 1; i > 0; i--) _vazoes.Enqueue(v);
                while (_vazoes.Count > 12) _vazoes.Dequeue();
                _vazao = Math.Max(125_000, _vazoes.OrderDescending().Skip(Math.Min(2, _vazoes.Count - 1)).First());
            }
            // Com fila e chegando bem menos que o passo, a medida antiga estava otimista: vale a de agora.
            if (_fila && _cheio && v < _vazao * 0.8) { _pico = Math.Max(_pico, v); if (++_baixos >= 3) { _vazoes.Clear(); _vazoes.Enqueue(_vazao = Math.Max(125_000, _pico * 1.05)); (_baixos, _pico) = (0, 0); } }
            else (_baixos, _pico) = (0, 0);
            if (_arranque)
            {
                if (_vazao > _melhor * 1.15) (_melhor, _semCrescer) = (_vazao, 0);
                // Só para de acelerar com fila de verdade; uma engasgada do computador não conta.
                else if (_cheio && ++_semCrescer >= (_fila ? 4 : 14)) { _arranque = false; (_fase, _faseEm) = (1, t); }
            }
            else if (t - _faseEm > (_fase == 0 ? 0.45 : Math.Max(0.3, _atraso)))
            {
                // Enquanto acelerar der resultado, continua acelerando.
                var subiu = _fase == 0 && _vazao > _melhor * 1.08;
                (_fase, _faseEm) = (subiu ? 0 : (_fase + 1) % Ciclo.Length, t);
                if (_vazao > _recorde || t - _recordeEm > 120) (_recorde, _recordeEm) = (_vazao, t);
                // Ficou lento por um tempo e a fila sumiu: tenta voltar ao que já deu, sem esperar os passos pequenos.
                if (!_fila && _vazao < _recorde * 0.6 && t - _voltou > 3)
                {
                    _voltou = t;
                    _vazoes.Clear();
                    _melhor = _vazao = Math.Max(_vazao, _recorde / 6);
                    (_arranque, _semCrescer) = (true, 0);
                }
                if (subiu && !_fila) (_arranque, _semCrescer) = (true, 0); // cabia bem mais: volta a acelerar
                if (_fase == 0) _melhor = _vazao;
            }
        }
    }

    /// <summary>Medições desde a última leitura: chegou/passo, fase, em voo e atraso.</summary>
    public string Notas() { lock (_trava) { var n = string.Join(' ', _notas); _notas.Clear(); return n; } }

    public override string ToString() { lock (_trava) return $"{_vazao * 8 / 1e6:0} Mbps, atraso {_atraso * 1000:0} ms, {(_arranque ? "acelerando" : "estável")}"; }
}

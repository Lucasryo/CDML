using CDML.Aplicacao.Consultorio;
using CDML.Web.Design;

namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// v116 (dono): o atendimento em partes, uma de cada vez (Evolução · Receita · Atestado · Exames e laudos · Arquivos), mais o mapa
/// do corpo e as evoluções anteriores, de leitura. A contagem de cada aba é o que já existe neste atendimento. O pé do Finalizar
/// diz o que falta conferir (regra daqui, sobre o que está digitado e não foi gravado) e leva à parte com um clique.
/// Arquivo à parte: a Atendimento.razor não cresce.
/// </summary>
public partial class Atendimento
{
    private const string AbaEvolucao = "evolucao", AbaReceita = "receita", AbaAtestado = "atestado", AbaExames = "exames",
        AbaArquivos = "arquivos", AbaMapa = "mapa", AbaAnteriores = "anteriores";

    private string _aba = AbaEvolucao;

    /// <summary>De 1024 a 1279 a coluna do paciente nasce recolhida (Design, v116); o "Paciente" da faixa a abre no lugar.</summary>
    private bool _pacienteAberto;


    /// <summary>O que falta conferir antes de finalizar: o texto do selo e a parte aonde ele leva.</summary>
    private sealed record Pendencia(string Chave, string Texto, string Aba);

    /// <summary>Na aba do mapa ou das evoluções anteriores, as cinco partes ficam montadas, mas escondidas.</summary>
    private bool ForaDasPartes => _aba is AbaMapa or AbaAnteriores;

    /// <summary>A parte que aparece (a das partes; no mapa e nas anteriores, a evolução, que fica por trás).</summary>
    private string ParteVisivel => ForaDasPartes ? AbaEvolucao : _aba;

    private bool AbaValida(string aba) =>
        aba is AbaEvolucao or AbaReceita or AbaAtestado or AbaExames or AbaArquivos or AbaAnteriores || (aba == AbaMapa && _mapaLigado);

    private IReadOnlyList<Aba> AbasDoAtendimento(AtendimentoNaTela a)
    {
        static int? Conta(int n) => n > 0 ? n : null;
        var abas = new List<Aba>
        {
            new(AbaEvolucao, "Evolução"),
            new(AbaReceita, "Receita", Conta(a.Prescricoes.Count)),
            new(AbaAtestado, "Atestado", Conta(a.Atestados.Count)),
            new(AbaExames, "Exames e laudos", Conta(a.Exames.Count + (_extras?.Documentos.Count ?? 0))),
            new(AbaArquivos, "Arquivos", Conta(a.Anexos.Count)),
        };
        if (_mapaLigado) abas.Add(new(AbaMapa, "Mapa do corpo", Conta(a.ExameAtualPorRegiao.Count)));
        abas.Add(new(AbaAnteriores, "Evoluções anteriores", Conta(EvolucoesAnterioresNoHistorico())));
        return abas;
    }

    /// <summary>Quantas evoluções o paciente tem antes desta (as do histórico, sem a de hoje).</summary>
    private int EvolucoesAnterioresNoHistorico() =>
        _historico?.Itens.Count(i => i.Tipo == TipoNoHistorico.Evolucao && i.AtendimentoId != Id) ?? 0;

    private void TrocarAba(string aba)
    {
        if (!AbaValida(aba)) return;
        _aba = aba;
        _historicoNoMapa = null;
        if (aba != AbaMapa) _regiaoDoMapa = null;
    }

    private void AbrirMapa(string? regiao)
    {
        if (!_mapaLigado) return; // sem o recurso, a aba do mapa não existe: a tela não fica sem parte nem pé (Qualidade, N2)
        _regiaoDoMapa = regiao;
        _historicoNoMapa = null;
        _aba = AbaMapa;
    }

    private void VerNoMapa(EvolucaoNoMapa e)
    {
        if (!_mapaLigado) return; // sem o recurso, a aba do mapa não existe: a tela não fica sem parte nem pé (Qualidade, N2)
        _historicoNoMapa = e;
        _regiaoDoMapa = null;
        _aba = AbaMapa;
    }

    /// <summary>
    /// O que está na tela e ainda não foi feito: a evolução em branco (o finalizar recusa), a lacuna ___ de modelo, a receita
    /// escrita e não emitida, o exame escrito e não pedido e o CID do atestado escrito sem emitir. Nada aqui bloqueia: só avisa.
    /// </summary>
    private IReadOnlyList<Pendencia> Pendencias()
    {
        var lista = new List<Pendencia>();
        if (string.IsNullOrWhiteSpace(_ev.Texto)) lista.Add(new("evolucao", "Evolução em branco", AbaEvolucao));
        else if (_ev.Texto.Contains("___", StringComparison.Ordinal)) lista.Add(new("lacuna", "Lacuna ___ no texto", AbaEvolucao));
        if (!string.IsNullOrWhiteSpace(_itens)) lista.Add(new("receita", "Receita não emitida", AbaReceita));
        if (!string.IsNullOrWhiteSpace(_cidAtestado)) lista.Add(new("atestado", "Atestado não emitido", AbaAtestado));
        if (!string.IsNullOrWhiteSpace(_exame)) lista.Add(new("exame", "Exame não pedido", AbaExames));
        return lista;
    }
}

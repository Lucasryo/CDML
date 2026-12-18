using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using M = CDML.Aplicacao.Financeiro.Repasses.MontagemDaTabelaDoRepasse;

namespace CDML.Web.Previa;

/// <summary>
/// "Valores do repasse" na prévia (Telas__Previa=true): regras inventadas em memória, com os profissionais fictícios do cadastro da
/// prévia, montadas e mudadas pela MESMA montagem do serviço real (<see cref="M"/>). Só a leitura do banco fica de fora.
/// </summary>
public sealed class TabelaDoRepasseDaPrevia : ITabelaDoRepasseNaTela
{
    private static readonly Guid ConvenioA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Assistencia = Guid.Parse("00000000-0000-0000-0000-0000000000a4");
    private static readonly Autor Usuaria = new(null, BancoDaPrevia.Usuaria);

    private readonly object _trava = new();
    private readonly IRelogio _relogio;
    private readonly List<(Guid Id, string Nome)> _profissionais;
    private readonly List<RegraDeRepasse> _regras = [];

    private static readonly List<ColunaDoRepasse> Colunas =
        [new(null, "Particular", false), new(Assistencia, "Assistência Exemplo", false), new(ConvenioA, "Convênio Fictício A", true)];

    private static readonly IReadOnlyList<M.TipoNaTabela> Tipos = M.ComAsNaturezas(
    [
        new(Guid.Parse("00000000-0000-0000-0000-0000000000c1"), "Consulta clínica", TipoDeAgendamento.Consulta, "10101012"),
        new(Guid.Parse("00000000-0000-0000-0000-0000000000c2"), "Retorno", TipoDeAgendamento.Retorno, null),
        new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"), "Ultrassom Exemplo", TipoDeAgendamento.Exame, "40901114"),
        new(Guid.Parse("00000000-0000-0000-0000-0000000000c3"), "Sessão de psicoterapia", TipoDeAgendamento.Sessao, "50000470"),
    ]);

    private static readonly List<M.PacoteNaTabela> Pacotes =
        [new(Guid.Parse("00000000-0000-0000-0000-0000000000d1"), "Pacote de 10 sessões", TipoDeAgendamento.Sessao, "50000470", Guid.Parse("00000000-0000-0000-0000-0000000000c3"))];

    public TabelaDoRepasseDaPrevia(IRelogio relogio, CadastrosDoFaturamentoDaPrevia cadastros)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(cadastros);
        _relogio = relogio;
        lock (cadastros.Trava) _profissionais = cadastros.Profissionais.Where(p => p.Ativo).OrderBy(p => p.Nome).Select(p => (p.ProfissionalId, p.Nome)).ToList();
        var desde = new DateOnly(relogio.Hoje.Year, 1, 1).AddMonths(-5);
        RegraDeRepasse Regra(Guid profissional, Guid? convenio, string? codigo, TipoDeRepasse tipo, decimal valor, OrigemDaRegra origem, Guid? tipoId = null) =>
            RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(profissional, convenio, codigo, tipoId is null ? null : Tipos.First(t => t.Id == tipoId).Nome, tipo, valor,
                BaseDoRepasse.Recebido, desde, origem, null, CalculoDoParticular.Liquido, tipoId), Usuaria, relogio.Agora.AddDays(-30));
        foreach (var (id, _) in _profissionais)
        {
            _regras.Add(Regra(id, null, null, TipoDeRepasse.Percentual, 50m, OrigemDaRegra.Particular));
            _regras.Add(Regra(id, ConvenioA, null, TipoDeRepasse.Percentual, 60m, OrigemDaRegra.Convenio));
        }

        if (_profissionais.Count > 0)
        {
            var primeiro = _profissionais[0].Id;
            _regras.Add(Regra(primeiro, null, null, TipoDeRepasse.ValorFixoPorAtendimento, 80m, OrigemDaRegra.Particular, Tipos[0].Id));
            _regras.Add(Regra(primeiro, ConvenioA, "40901114", TipoDeRepasse.Percentual, 40m, OrigemDaRegra.Convenio));
        }
    }

    public async Task<TabelaDoRepasse> LerAsync(Guid? profissionalId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (_trava)
        {
            var id = _profissionais.Any(p => p.Id == profissionalId) ? profissionalId : _profissionais.FirstOrDefault().Id;
            var hoje = _relogio.Hoje;
            var linhas = id is { } p && p != Guid.Empty ? M.Montar(p, _regras, Colunas, Tipos, Pacotes, hoje) : [];
            return new TabelaDoRepasse(_profissionais.Select(x => new OpcaoDeLista(x.Id, x.Nome, null)).ToList(), id, Colunas, linhas, hoje, Pode: true);
        }
    }

    public async Task<ResultadoDaAcao> DefinirAsync(PedidoDeValorDoRepasse pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        await Espera.Curta(ct);
        lock (_trava)
        {
            var coluna = Colunas.FirstOrDefault(c => c.ConvenioId == pedido.ConvenioId);
            var tipo = pedido.Linha == LinhaDoRepasse.Geral ? null : Tipos.FirstOrDefault(t => pedido.Linha == t.Chave);
            if (coluna is null || (tipo is null && pedido.Linha != LinhaDoRepasse.Geral)) return ResultadoDaAcao.Recusado("Este valor não se muda aqui: recarregue a tabela.");
            try
            {
                var (_, nova) = M.Mudar(_regras, pedido.ProfissionalId, tipo, coluna, pedido.Texto, M.ValeDesde(pedido.ValeDesde, _relogio.Hoje), Usuaria, _relogio.Agora);
                if (nova is not null) _regras.Add(nova);
                return ResultadoDaAcao.Feito(TabelaDoRepasseSobreOMotor.Gravado);
            }
            catch (RegraVioladaException e)
            {
                return CadastrosDoFaturamentoDaPrevia.Erro(e.Campo == "valeDesde" ? "ValeDesde" : "Valor", e.Message);
            }
        }
    }
}

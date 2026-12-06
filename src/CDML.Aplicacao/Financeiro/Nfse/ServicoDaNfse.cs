using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Nfse;

public sealed record ConfiguracaoDaNfseNaTela(string? ItemDaListaDeServicos, string? CodigoDeTributacaoMunicipal, decimal? AliquotaDoIss, string? Descricao, bool Configurada);

public sealed record NotaNaTela(Guid Id, DateOnly Data, string Tomador, string? CpfDoTomador, decimal Valor, decimal Iss, string Discriminacao, string ItemDaListaDeServicos,
    decimal AliquotaDoIss, SituacaoDaNfse Situacao, string? Numero, string? CodigoDeVerificacao, string? MotivoDoCancelamento, string? Quem);

public sealed record NotasDoPeriodo(IReadOnlyList<NotaNaTela> Notas, int AEmitir, decimal ValorAEmitir, int Emitidas, decimal ValorEmitido, decimal IssEmitido, int SemCpf);

public interface IServicoDaNfse
{
    Task<ConfiguracaoDaNfseNaTela> ConfiguracaoAsync(CancellationToken ct = default);

    Task<Resultado> ConfigurarAsync(string? item, string? codigoMunicipal, decimal aliquota, string? descricao, CancellationToken ct = default);

    /// <summary>
    /// Cria a nota "a emitir" de cada recebimento de paciente do período que ainda não tem nota (o que já tem não muda).
    /// Pede a configuração. Devolve quantas notas novas.
    /// </summary>
    Task<Resultado<int>> PrepararAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);

    Task<NotasDoPeriodo> ListarAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);

    /// <summary>Registra o número e o código de verificação que o emissor nacional devolveu.</summary>
    Task<Resultado> RegistrarEmissaoAsync(Guid notaId, string? numero, string? codigoDeVerificacao, CancellationToken ct = default);

    Task<Resultado> CancelarAsync(Guid notaId, string? motivo, CancellationToken ct = default);
}

/// <summary>
/// NFS-e do particular (LC 214/2025, padrão nacional obrigatório desde 01/2026). Sem certificado nem API ligados, a clínica emite
/// no emissor nacional da web e registra aqui o número: a tela deixa os dados prontos para copiar e diz o que falta. A emissão
/// automática (API com certificado A1) é decisão do dono, com custo: não há envio a terceiro neste serviço.
/// </summary>
public sealed class ServicoDaNfse(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDaNfse
{
    public async Task<ConfiguracaoDaNfseNaTela> ConfiguracaoAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var c = await ConfigAsync(false, ct).ConfigureAwait(false);
        return c is null ? new(null, null, null, null, false) : new(c.ItemDaListaDeServicos, c.CodigoDeTributacaoMunicipal, c.AliquotaDoIss, c.Descricao, true);
    }

    public Task<Resultado> ConfigurarAsync(string? item, string? codigoMunicipal, decimal aliquota, string? descricao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            var atual = await ConfigAsync(true, ct).ConfigureAwait(false);
            var c = ConfiguracaoDaNfse.Definir(atual, item ?? string.Empty, codigoMunicipal, aliquota, descricao ?? string.Empty, Autor, Agora);
            if (atual is null) Dados.Adicionar(c);
            Auditar("nfse.configurada", nameof(ConfiguracaoDaNfse), c.Id, $"NFS-e: item {c.ItemDaListaDeServicos}, ISS {c.AliquotaDoIss:0.##}%");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<int>> PrepararAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Receber, async () =>
        {
            if (ate < de) throw new RegraVioladaException("A data final é antes da inicial.", "periodo");
            var config = await ConfigAsync(false, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Configure a NFS-e antes: item da lista de serviços, alíquota do ISS e descrição.", "configuracao");
            // Uma nota por pagamento, não por forma (B27, v13): o balcão grava um movimento por forma (dinheiro + PIX), então os
            // recebimentos do mesmo título no mesmo dia são UM serviço prestado e viram uma nota só, com a soma. A nota guarda o
            // primeiro movimento do grupo; o grupo inteiro conta como "com nota" pelo título e dia.
            var comNota = await Dados.ListarAsync(
                from n in Dados.Ler<NotaFiscalDeServico>()
                join m in Dados.Ler<Movimento>() on n.MovimentoId equals m.Id
                select new { n.MovimentoId, m.TituloId, m.Data }, ct).ConfigureAwait(false);
            var movimentosComNota = comNota.Select(x => x.MovimentoId).ToHashSet();
            var gruposComNota = comNota.Where(x => x.TituloId is not null).Select(x => (x.TituloId!.Value, x.Data)).ToHashSet();
            var lidos = await Dados.ListarAsync(
                from m in Dados.Ler<Movimento>()
                join c in Dados.Ler<Contraparte>() on m.ContraparteId equals c.Id
                where m.Tipo == TipoDeMovimento.Recebimento && m.EstornadoPorId == null && m.EstornoDeId == null && m.Data >= de && m.Data <= ate
                    && c.Tipo == TipoDeContraparte.Paciente
                orderby m.Data, m.RegistradoEm
                select new { m.Id, m.TituloId, m.Data, m.Valor, m.Descricao, m.Observacao, Paciente = c.Id, c.Nome, c.Documento }, ct).ConfigureAwait(false);
            var recebidos = lidos
                .Where(m => !movimentosComNota.Contains(m.Id) && !(m.TituloId is { } t && gruposComNota.Contains((t, m.Data))))
                // v114: o lançamento refeito pela troca de forma não é receita nova; a conta que já tem nota não ganha outra.
                .Where(m => !(m.Observacao?.StartsWith(Movimento.ObservacaoDoAjusteDeForma, StringComparison.Ordinal) == true && comNota.Any(x => x.TituloId == m.TituloId)))
                .GroupBy(m => (Chave: m.TituloId ?? m.Id, m.Data, m.Paciente))
                .Select(g => new { g.First().Id, g.Key.Data, Valor = g.Sum(x => x.Valor), g.First().Descricao, g.Key.Paciente, g.First().Nome, g.First().Documento })
                .ToList();
            foreach (var r in recebidos)
            {
                var cpf = r.Documento is { Length: 11 } d ? d : null;
                Dados.Adicionar(NotaFiscalDeServico.AEmitir(r.Id, r.Paciente, r.Nome, cpf, r.Data, r.Valor, r.Descricao, config, Autor, Agora));
            }

            if (recebidos.Count > 0)
            {
                Auditar("nfse.preparadas", nameof(NotaFiscalDeServico), null, $"{Plural.Contagem(recebidos.Count, "nota a emitir", "notas a emitir")} de {de:dd/MM/yyyy} a {ate:dd/MM/yyyy}");
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }

            return recebidos.Count;
        }, ct);

    public async Task<NotasDoPeriodo> ListarAsync(DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        ExigirVer();
        var notas = await Dados.ListarAsync(Dados.Ler<NotaFiscalDeServico>().Where(n => n.DataDoServico >= de && n.DataDoServico <= ate)
            .OrderBy(n => n.Situacao).ThenBy(n => n.DataDoServico).ThenBy(n => n.Tomador), ct).ConfigureAwait(false);
        var lista = notas.Select(n => new NotaNaTela(n.Id, n.DataDoServico, n.Tomador, n.CpfDoTomador, n.Valor, n.Iss, n.Discriminacao, n.ItemDaListaDeServicos, n.AliquotaDoIss,
            n.Situacao, n.Numero, n.CodigoDeVerificacao, n.MotivoDoCancelamento, n.EmitidaPorNome ?? n.CanceladaPorNome)).ToList();
        var aEmitir = lista.Where(n => n.Situacao == SituacaoDaNfse.AEmitir).ToList();
        var emitidas = lista.Where(n => n.Situacao == SituacaoDaNfse.Emitida).ToList();
        return new NotasDoPeriodo(lista, aEmitir.Count, aEmitir.Sum(n => n.Valor), emitidas.Count, emitidas.Sum(n => n.Valor), emitidas.Sum(n => n.Iss),
            aEmitir.Count(n => n.CpfDoTomador is null));
    }

    public Task<Resultado> RegistrarEmissaoAsync(Guid notaId, string? numero, string? codigoDeVerificacao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Receber, async () =>
        {
            var n = await NotaAsync(notaId, ct).ConfigureAwait(false);
            n.RegistrarEmissao(numero, codigoDeVerificacao, Autor, Agora);
            Auditar("nfse.emitida", nameof(NotaFiscalDeServico), n.Id, $"NFS-e nº {n.Numero} de {Moeda(n.Valor)} para {n.Tomador}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> CancelarAsync(Guid notaId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.CancelarDocumentos, async () =>
        {
            var n = await NotaAsync(notaId, ct).ConfigureAwait(false);
            var eraEmitida = n.Situacao == SituacaoDaNfse.Emitida;
            n.Cancelar(motivo, Autor, Agora);
            Auditar("nfse.cancelada", nameof(NotaFiscalDeServico), n.Id,
                $"NFS-e {(eraEmitida ? $"nº {n.Numero}" : "a emitir")} de {n.Tomador} cancelada{(eraEmitida ? " (cancelar também no emissor nacional)" : "")}", n.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private Task<NotaFiscalDeServico> NotaAsync(Guid id, CancellationToken ct) =>
        ObterAsync(Dados.Consultar<NotaFiscalDeServico>().Where(n => n.Id == id), "Nota não encontrada: recarregue a lista.", "nota", ct);

    private Task<ConfiguracaoDaNfse?> ConfigAsync(bool rastrear, CancellationToken ct) =>
        Dados.PrimeiroAsync((rastrear ? Dados.Consultar<ConfiguracaoDaNfse>() : Dados.Ler<ConfiguracaoDaNfse>()).Where(c => c.Id == ConfiguracaoDaNfse.IdUnico), ct);
}

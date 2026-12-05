using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>Convênios de faturamento e tabela de preço: criar, pausar, encerrar; excluir só o que nunca foi usado.</summary>
public sealed partial class ServicoDeConvenios(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ITransacaoDoBanco transacao)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeConvenios
{
    public Task<Resultado<Guid>> CriarAsync(DadosDoConvenioDeFaturamento dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var contraparte = await ContraparteDoConvenioAsync(dados.ContraparteId, ct).ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.ContraparteId == dados.ContraparteId), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"{contraparte.Nome} já tem o faturamento configurado: edite o existente.", "contraparte");
            }

            await ConferirCategoriaAsync(dados.CategoriaDeReceitaId, ct).ConfigureAwait(false);
            var c = ConvenioDeFaturamento.Criar(dados.ContraparteId, dados.RegistroAns, dados.PrazoDeEnvioEmDias, dados.PrazoDePagamentoEmDias,
                dados.ExigeAutorizacao, dados.ProcedimentosQueExigemAutorizacao, dados.CategoriaDeReceitaId, Agora, dados.EhOperadoraAns);
            c.DefinirTiss(dados.VersaoTiss, dados.PrazoDeRecursoEmDias, dados.CodigoDaClinicaNaOperadora);
            contraparte.DefinirPrazoDeRecebimento(c.PrazoDePagamentoEmDias);
            Dados.Adicionar(c);
            Auditar("convenio.criado", nameof(ConvenioDeFaturamento), c.Id, $"Faturamento configurado para {contraparte.Nome} ({Ans(c)})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return c.Id;
        }, ct);

    public Task<Resultado<Guid>> CriarComCadastroAsync(string nome, string? cnpj, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            if (string.IsNullOrWhiteSpace(nome))
            {
                throw new RegraVioladaException("Escreva o nome do convênio (como aparece no cartão do paciente).", "nome");
            }

            var contraparte = Contraparte.Criar(TipoDeContraparte.Convenio, nome, string.IsNullOrWhiteSpace(cnpj) ? null : cnpj, Agora);
            if (contraparte.Documento is { } documento
                && await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Documento == documento && x.Tipo == TipoDeContraparte.Convenio).Select(x => x.Nome), ct).ConfigureAwait(false) is { } outro)
            {
                throw new RegraVioladaException($"Este CNPJ já está no cadastro de {outro}: escolha esse convênio na lista.", "documento");
            }

            if (await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(x => x.Tipo == TipoDeContraparte.Convenio && x.Nome == contraparte.Nome), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"Já existe um convênio chamado {contraparte.Nome}: escolha-o na lista.", "nome");
            }

            await ConferirCategoriaAsync(dados.CategoriaDeReceitaId, ct).ConfigureAwait(false);
            var c = ConvenioDeFaturamento.Criar(contraparte.Id, dados.RegistroAns, dados.PrazoDeEnvioEmDias, dados.PrazoDePagamentoEmDias,
                dados.ExigeAutorizacao, dados.ProcedimentosQueExigemAutorizacao, dados.CategoriaDeReceitaId, Agora, dados.EhOperadoraAns);
            c.DefinirTiss(dados.VersaoTiss, dados.PrazoDeRecursoEmDias, dados.CodigoDaClinicaNaOperadora);
            contraparte.DefinirPrazoDeRecebimento(c.PrazoDePagamentoEmDias);
            Dados.Adicionar(contraparte);
            Dados.Adicionar(c);
            Auditar("contraparte.criada", nameof(Contraparte), contraparte.Id, $"Cadastro do convênio {contraparte.Nome}");
            Auditar("convenio.criado", nameof(ConvenioDeFaturamento), c.Id, $"Faturamento configurado para {contraparte.Nome} ({Ans(c)})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return c.Id;
        }, ct);

    public Task<Resultado> AlterarAsync(Guid convenioId, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var c = await ObterAsync(Dados.Consultar<ConvenioDeFaturamento>().Where(x => x.Id == convenioId), "Convênio não encontrado.", null, ct).ConfigureAwait(false);
            if (dados.ContraparteId != c.ContraparteId)
            {
                throw new RegraVioladaException("O cadastro do convênio não muda: configure outro convênio.", "contraparte");
            }

            await ConferirCategoriaAsync(dados.CategoriaDeReceitaId, ct).ConfigureAwait(false);
            if (c.EhOperadoraAns && !dados.EhOperadoraAns)
            {
                await ConferirQuePodeDeixarDeSerOperadoraAsync(c.Id, ct).ConfigureAwait(false);
            }

            c.Alterar(dados.RegistroAns, dados.PrazoDeEnvioEmDias, dados.PrazoDePagamentoEmDias, dados.ExigeAutorizacao, dados.ProcedimentosQueExigemAutorizacao, dados.CategoriaDeReceitaId,
                dados.EhOperadoraAns);
            c.DefinirTiss(dados.VersaoTiss, dados.PrazoDeRecursoEmDias, dados.CodigoDaClinicaNaOperadora);
            var contraparte = await ContraparteDoConvenioAsync(c.ContraparteId, ct).ConfigureAwait(false);
            contraparte.DefinirPrazoDeRecebimento(c.PrazoDePagamentoEmDias);
            Auditar("convenio.alterado", nameof(ConvenioDeFaturamento), c.Id, $"Faturamento de {contraparte.Nome} alterado: envio em {c.PrazoDeEnvioEmDias} dias, pagamento em {c.PrazoDePagamentoEmDias} dias");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private static string Ans(ConvenioDeFaturamento c) => c.EhOperadoraAns ? $"ANS {c.RegistroAns}" : "não é operadora ANS";

    /// <summary>
    /// v92: a operadora que passa a "não é operadora ANS" não pode deixar guia pela metade nem horário marcado que geraria guia: o
    /// faturamento termina as guias e a recepção passa os horários para o particular antes.
    /// </summary>
    private async Task ConferirQuePodeDeixarDeSerOperadoraAsync(Guid convenioId, CancellationToken ct)
    {
        if (await Dados.ExisteAsync(Dados.Ler<Guia>().Where(g => g.ConvenioId == convenioId && (g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta)), ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException("Este convênio tem guia ainda não registrada: termine as guias no faturamento antes de marcar que não é operadora ANS.", "ehOperadoraAns");
        }

        var hoje = Hoje;
        if (await Dados.ExisteAsync(Dados.Ler<Dominio.Recepcao.Agendamento>().Where(a => a.ConvenioId == convenioId && a.Data >= hoje
                && (a.Situacao == Dominio.Recepcao.SituacaoDoAgendamento.Agendado || a.Situacao == Dominio.Recepcao.SituacaoDoAgendamento.Confirmado
                    || a.Situacao == Dominio.Recepcao.SituacaoDoAgendamento.Chegou || a.Situacao == Dominio.Recepcao.SituacaoDoAgendamento.EmAtendimento)), ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException("Há horários marcados por este convênio, que gerariam guia: troque-os para particular na agenda antes de marcar que não é operadora ANS.", "ehOperadoraAns");
        }
    }

    public Task<Resultado> PausarAsync(Guid convenioId, CancellationToken ct = default) => MudarSituacaoAsync(convenioId, c => c.Pausar(), "convenio.pausado", "pausado", ct);

    public Task<Resultado> ReativarAsync(Guid convenioId, CancellationToken ct = default) => MudarSituacaoAsync(convenioId, c => c.Reativar(), "convenio.reativado", "reativado", ct);

    public Task<Resultado> EncerrarAsync(Guid convenioId, DateOnly? em = null, CancellationToken ct = default) =>
        MudarSituacaoAsync(convenioId, c => c.Encerrar(em ?? Hoje), "convenio.encerrado", "encerrado", ct);

    public Task<Resultado> ExcluirAsync(Guid convenioId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<ConvenioDeFaturamento>().Where(x => x.Id == convenioId), "Convênio não encontrado.", null, ct).ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<Guia>().Where(g => g.ConvenioId == convenioId), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Este convênio já tem guia: não se exclui, encerre.", "convenio");
            }

            foreach (var preco in await Dados.ListarAsync(Dados.Consultar<PrecoDeProcedimento>().Where(p => p.ConvenioId == convenioId), ct).ConfigureAwait(false))
            {
                Dados.Remover(preco);
            }

            Dados.Remover(c);
            Auditar("convenio.excluido", nameof(ConvenioDeFaturamento), c.Id, $"Faturamento do convênio excluído ({Ans(c)}, nunca usado)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> IncluirPrecoAsync(NovoPreco preco, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(preco);
            var c = await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(x => x.Id == preco.ConvenioId), "Convênio não encontrado.", "convenio", ct).ConfigureAwait(false);
            if (c.Situacao == SituacaoDoConvenio.Encerrado)
            {
                throw new RegraVioladaException("Convênio encerrado não recebe preço novo.", "convenio");
            }

            var novo = PrecoDeProcedimento.Criar(c.Id, preco.CodigoTuss, preco.Descricao, preco.Valor, preco.VigenteDe, Autor, Agora, preco.CodigoTabela);
            var codigo = novo.CodigoTuss;
            var abertos = await Dados.ListarAsync(Dados.Consultar<PrecoDeProcedimento>().Where(p => p.ConvenioId == c.Id && p.CodigoTuss == codigo && (p.VigenteAte == null || p.VigenteAte >= preco.VigenteDe)), ct).ConfigureAwait(false);
            foreach (var anterior in abertos)
            {
                anterior.EncerrarAntesDe(novo.VigenteDe, Autor, Agora);
            }

            Dados.Adicionar(novo);
            Auditar("preco.incluido", nameof(ConvenioDeFaturamento), c.Id, $"Preço de {novo.CodigoTuss} ({novo.Descricao}): {Moeda(novo.Valor)} a partir de {novo.VigenteDe:dd/MM/yyyy}");

            // Preço retroativo: rascunho e pronta do período passam a usar o preço novo na hora (a lista
            // mostra o valor certo); a pronta volta a rascunho, com o aviso do que mudou. Baixada nunca muda.
            var inicio = novo.VigenteDe;
            var afetadas = await Dados.ListarAsync(Dados.Consultar<Guia>().Where(g => g.ConvenioId == c.Id
                && (g.Situacao == SituacaoDaGuia.Rascunho || g.Situacao == SituacaoDaGuia.Pronta)
                && g.DataDoAtendimento >= inicio && g.Itens.Any(i => i.CodigoTuss == codigo)), ct).ConfigureAwait(false);
            foreach (var guia in afetadas)
            {
                var estava = guia.Situacao;
                if (guia.AtualizarPrecoRetroativo(codigo, novo.Valor, novo.Descricao, novo.CodigoTabela))
                {
                    Auditar("guia.preco.alterado", nameof(Guia), guia.Id, estava == SituacaoDaGuia.Pronta
                        ? $"Guia {guia.Numero} voltou a rascunho: o preço de {codigo} na data do atendimento passou a {Moeda(novo.Valor)}"
                        : $"Guia {guia.Numero}: o preço de {codigo} na data do atendimento passou a {Moeda(novo.Valor)}");
                }
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    public Task<Resultado> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            var p = await ObterAsync(Dados.Consultar<PrecoDeProcedimento>().Where(x => x.Id == precoId), "Preço não encontrado.", null, ct).ConfigureAwait(false);
            p.Encerrar(ultimoDia, Autor, Agora);
            Auditar("preco.encerrado", nameof(ConvenioDeFaturamento), p.ConvenioId, $"Preço de {p.CodigoTuss} vale até {ultimoDia:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> ExcluirPrecoAsync(Guid precoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            var p = await ObterAsync(Dados.Consultar<PrecoDeProcedimento>().Where(x => x.Id == precoId), "Preço não encontrado.", null, ct).ConfigureAwait(false);
            if (await PrecoUsadoAsync(Dados, p, ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Este preço já foi usado em guia: não se exclui; faça-o parar de valer.", "preco");
            }

            Dados.Remover(p);
            Auditar("preco.excluido", nameof(ConvenioDeFaturamento), p.ConvenioId, $"Preço de {p.CodigoTuss} ({Moeda(p.Valor)}, desde {p.VigenteDe:dd/MM/yyyy}) excluído, nunca usado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>Alguma guia (não rascunho) usou este preço: mesmo convênio e código, atendimento dentro da vigência.</summary>
    internal static Task<bool> PrecoUsadoAsync(IDadosDoFinanceiro dados, PrecoDeProcedimento p, CancellationToken ct)
    {
        var ate = p.VigenteAte ?? DateOnly.MaxValue;
        return dados.ExisteAsync(dados.Ler<Guia>().Where(g => g.ConvenioId == p.ConvenioId && g.Situacao != SituacaoDaGuia.Rascunho && g.Situacao != SituacaoDaGuia.Cancelada
            && g.DataDoAtendimento >= p.VigenteDe && g.DataDoAtendimento <= ate && g.Itens.Any(i => i.CodigoTuss == p.CodigoTuss)), ct);
    }

    private Task<Resultado> MudarSituacaoAsync(Guid convenioId, Action<ConvenioDeFaturamento> mudar, string acao, string verbo, CancellationToken ct) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            var c = await ObterAsync(Dados.Consultar<ConvenioDeFaturamento>().Where(x => x.Id == convenioId), "Convênio não encontrado.", null, ct).ConfigureAwait(false);
            mudar(c);
            Auditar(acao, nameof(ConvenioDeFaturamento), c.Id, $"Convênio {verbo} ({Ans(c)})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<Contraparte> ContraparteDoConvenioAsync(Guid id, CancellationToken ct)
    {
        var c = await ObterAsync(Dados.Consultar<Contraparte>().Where(x => x.Id == id), "Cadastro do convênio não encontrado.", "contraparte", ct).ConfigureAwait(false);
        if (c.Tipo != TipoDeContraparte.Convenio)
        {
            throw new RegraVioladaException($"{c.Nome} não está cadastrado como convênio: escolha um cadastro do tipo Convênio.", "contraparte");
        }

        return c;
    }

    private async Task ConferirCategoriaAsync(Guid categoriaId, CancellationToken ct)
    {
        var categoria = await ObterAsync(Dados.Ler<Categoria>().Where(x => x.Id == categoriaId), "Escolha a categoria de receita do convênio.", "categoria", ct).ConfigureAwait(false);
        categoria.ConferirLancamento(NaturezaDaCategoria.Receita);
    }
}

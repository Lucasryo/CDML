using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// v95 "Juntar convênios" (dono, 29/11/2026: dois cadastros que são o mesmo convênio). Tudo num salvamento só (uma
/// transação), com trilha; nada se apaga: o que sai fica encerrado, com o nome "(juntado em …)", e o preço que o que fica já tinha
/// na mesma chave vence (o do que sai vai ao histórico, com a vigência fechada). O que não se move sozinho (lote enviado, repasse
/// fechado, conta a receber do cadastro) impede a junção, com a frase de por quê.
/// </summary>
public sealed partial class ServicoDeConvenios
{
    public const int NomeMaximo = 200;

    public static string NomeDoJuntado(string nome, string fica)
    {
        var sufixo = $" (juntado em {fica})";
        return (nome.Length + sufixo.Length > NomeMaximo ? nome[..Math.Max(1, NomeMaximo - sufixo.Length)] : nome) + sufixo;
    }

    private sealed record Par(ConvenioDeFaturamento Sai, Contraparte CadastroQueSai, ConvenioDeFaturamento Fica, Contraparte CadastroQueFica);

    private async Task<Par> ParAsync(Guid sai, Guid fica, bool paraGravar, CancellationToken ct)
    {
        if (sai == fica) throw new RegraVioladaException("Escolha outro convênio: um convênio não se junta com ele mesmo.", "fica");
        var convenios = paraGravar
            ? await Dados.ListarAsync(Dados.Consultar<ConvenioDeFaturamento>().Where(c => c.Id == sai || c.Id == fica), ct).ConfigureAwait(false)
            : await Dados.ListarAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == sai || c.Id == fica), ct).ConfigureAwait(false);
        var s = convenios.FirstOrDefault(c => c.Id == sai) ?? throw new NaoEncontradoException("O convênio que sai não foi encontrado: recarregue a tela.");
        var f = convenios.FirstOrDefault(c => c.Id == fica) ?? throw new RegraVioladaException("Escolha o convênio que fica.", "fica");
        var ids = new List<Guid> { s.ContraparteId, f.ContraparteId };
        var cadastros = paraGravar
            ? await Dados.ListarAsync(Dados.Consultar<Contraparte>().Where(c => ids.Contains(c.Id)), ct).ConfigureAwait(false)
            : await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id)), ct).ConfigureAwait(false);
        return new Par(s, cadastros.Single(c => c.Id == s.ContraparteId), f, cadastros.Single(c => c.Id == f.ContraparteId));
    }

    public async Task<PreviaDaJuncao> PreverJuncaoAsync(Guid sai, Guid fica, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoFaturamento.Ver)) throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDoFaturamento.Ver));
        var par = await ParAsync(sai, fica, paraGravar: false, ct).ConfigureAwait(false);
        return await PreviaAsync(par, ct).ConfigureAwait(false);
    }

    private async Task<PreviaDaJuncao> PreviaAsync(Par par, CancellationToken ct)
    {
        var (sai, fica) = (par.Sai.Id, par.Fica.Id);
        var hoje = Hoje;
        // Leituras em sequência (o mesmo contexto), nunca em paralelo.
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.ConvenioId == sai || p.ConvenioId == fica), ct).ConfigureAwait(false);
        var tabela = await Dados.ListarAsync(Dados.Ler<PrecoDeProcedimento>().Where(p => p.ConvenioId == sai || p.ConvenioId == fica), ct).ConfigureAwait(false);
        var historico = precos.Count(p => p.ConvenioId == sai && Aberto(p.VigenteAte, hoje) && ConflitaNoQueFica(p, precos, fica, hoje))
            + tabela.Count(p => p.ConvenioId == sai && Aberto(p.VigenteAte, hoje) && ConflitaNoQueFica(p, tabela, fica, hoje));
        var agendamentos = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.ConvenioId == sai || a.TabelaDoConvenioId == sai), ct).ConfigureAwait(false);
        var carteirinhas = await Dados.ContarAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(c => c.ConvenioId == sai), ct).ConfigureAwait(false);
        var guias = await Dados.ContarAsync(Dados.Ler<Guia>().Where(g => g.ConvenioId == sai), ct).ConfigureAwait(false);
        var autorizacoes = await Dados.ContarAsync(Dados.Ler<AutorizacaoDoAgendamento>().Where(a => a.ConvenioId == sai), ct).ConfigureAwait(false);
        var regras = await Dados.ContarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ConvenioId == sai), ct).ConfigureAwait(false);

        var impedimentos = new List<string>();
        if (par.Fica.Situacao == SituacaoDoConvenio.Encerrado) impedimentos.Add($"{par.CadastroQueFica.Nome} está encerrado: escolha um convênio ativo para ficar.");
        if (par.Sai.Situacao == SituacaoDoConvenio.Encerrado) impedimentos.Add($"{par.CadastroQueSai.Nome} já está encerrado.");
        async Task Impede<T>(IQueryable<T> q, string frase)
        {
            var n = await Dados.ContarAsync(q, ct).ConfigureAwait(false);
            if (n > 0) impedimentos.Add(string.Format(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), frase, n));
        }

        await Impede(Dados.Ler<LoteDeGuias>().Where(l => l.ConvenioId == sai), "{0} lote(s) de guias já montado(s) para o convênio que sai: o lote vai à operadora com o registro dele.").ConfigureAwait(false);
        await Impede(Dados.Ler<ItemDoFechamentoDeRepasse>().Where(i => i.ConvenioId == sai), "{0} item(ns) de repasse já fechado(s) com o convênio que sai.").ConfigureAwait(false);
        await Impede(Dados.Ler<Titulo>().Where(t => t.ContraparteId == par.Sai.ContraparteId), "{0} conta(s) a receber no cadastro do convênio que sai.").ConfigureAwait(false);
        await Impede(Dados.Ler<PedidoDeEspera>().Where(x => x.ConvenioId == sai), "{0} pedido(s) na lista de espera com o convênio que sai.").ConfigureAwait(false);
        await Impede(Dados.Ler<PrazoDeRetorno>().Where(x => x.ConvenioId == sai), "{0} prazo(s) de retorno do convênio que sai.").ConfigureAwait(false);
        await Impede(Dados.Ler<RegraDeRetencao>().Where(x => x.ConvenioId == sai), "{0} regra(s) de retenção do convênio que sai.").ConfigureAwait(false);
        await Impede(Dados.Ler<LiberacaoDaTravaDeConsulta>().Where(x => x.ConvenioId == sai), "{0} liberação(ões) da trava de consulta do convênio que sai.").ConfigureAwait(false);
        await Impede(Dados.Ler<PedidoDeExameEmParceria>().Where(x => x.ConvenioId == sai), "{0} pedido(s) de exame em parceria do convênio que sai.").ConfigureAwait(false);

        return new PreviaDaJuncao(sai, par.CadastroQueSai.Nome, par.Sai.EhOperadoraAns, fica, par.CadastroQueFica.Nome, par.Fica.EhOperadoraAns,
            precos.Count(p => p.ConvenioId == sai) + tabela.Count(p => p.ConvenioId == sai), historico, agendamentos, carteirinhas, guias, autorizacoes, regras, impedimentos)
        {
            ImpedimentosSeOperadora = await ImpedimentosDaFormaAsync(par, true, ct).ConfigureAwait(false),
            ImpedimentosSeNaoOperadora = await ImpedimentosDaFormaAsync(par, false, ct).ConfigureAwait(false),
        };
    }

    private static bool Aberto(DateOnly? ate, DateOnly hoje) => ate is null || ate >= hoje;

    /// <summary>O preço do particular que sai tem, no que fica, um preço aberto da mesma chave (tipo, código, profissional, atendimento).</summary>
    private static bool ConflitaNoQueFica(PrecoDoParticular p, IEnumerable<PrecoDoParticular> todos, Guid fica, DateOnly hoje) =>
        todos.Any(o => o.ConvenioId == fica && Aberto(o.VigenteAte, hoje) && o.MesmaChave(p.Tipo, p.CodigoDoProcedimento, p.ProfissionalId, null, p.TipoDeAtendimentoId, fica));

    /// <summary>O preço do convênio que sai tem, no que fica, um preço aberto do mesmo código TUSS.</summary>
    private static bool ConflitaNoQueFica(PrecoDeProcedimento p, IEnumerable<PrecoDeProcedimento> todos, Guid fica, DateOnly hoje) =>
        todos.Any(o => o.ConvenioId == fica && Aberto(o.VigenteAte, hoje) && o.CodigoTuss == p.CodigoTuss);

    public Task<Resultado> JuntarAsync(Guid sai, Guid fica, bool ficaEhOperadoraAns, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Configurar, async () =>
        {
            // v114: duas gravações (a junção e, com os preços já no que fica, as contas dos horários que mudaram de forma): tudo ou nada.
            await using var aberta = await transacao.AbrirAsync(ct).ConfigureAwait(false);
            var par = await ParAsync(sai, fica, paraGravar: true, ct).ConfigureAwait(false);
            var previa = await PreviaAsync(par, ct).ConfigureAwait(false);
            if (!previa.PodeJuntar) throw new RegraVioladaException($"Não dá para juntar: {string.Join(" ", previa.Impedimentos)}", "fica");

            var hoje = Hoje;
            var nomeQueFica = par.CadastroQueFica.Nome;
            var nomeQueSai = par.CadastroQueSai.Nome;
            var daForma = ficaEhOperadoraAns ? previa.ImpedimentosSeOperadora : previa.ImpedimentosSeNaoOperadora;
            if (daForma.Count > 0) throw new RegraVioladaException($"Não dá para juntar: {string.Join(" ", daForma)}", "ficaEhOperadoraAns");

            // 1. O que fica: operadora ANS ou não (com o registro de um dos dois).
            if (par.Fica.EhOperadoraAns != ficaEhOperadoraAns)
            {
                var registro = ficaEhOperadoraAns ? new[] { par.Fica.RegistroAns, par.Sai.RegistroAns }.FirstOrDefault(r => r.Length == 6) : string.Empty;
                if (ficaEhOperadoraAns && registro is null)
                    throw new RegraVioladaException($"Para {nomeQueFica} ser operadora ANS, falta o registro ANS: cadastre-o no convênio antes de juntar.", "ficaEhOperadoraAns");
                par.Fica.Alterar(registro ?? string.Empty, par.Fica.PrazoDeEnvioEmDias, par.Fica.PrazoDePagamentoEmDias, par.Fica.ExigeAutorizacao,
                    par.Fica.ProcedimentosQueExigemAutorizacao, par.Fica.CategoriaDeReceitaId, ficaEhOperadoraAns);
                Auditar("convenio.alterado", nameof(ConvenioDeFaturamento), fica,
                    $"{nomeQueFica} passa a {(ficaEhOperadoraAns ? "operadora ANS" : "não ser operadora ANS (cobra como particular)")}, na junção com {nomeQueSai}");
            }

            // 2. Os preços: o da mesma chave que o que fica já tem vai ao histórico (fica o dele); todos passam ao que fica.
            var precos = await Dados.ListarAsync(Dados.Consultar<PrecoDoParticular>().Where(p => p.ConvenioId == sai || p.ConvenioId == fica), ct).ConfigureAwait(false);
            var historico = 0;
            foreach (var p in precos.Where(p => p.ConvenioId == sai).ToList())
            {
                if (Aberto(p.VigenteAte, hoje) && ConflitaNoQueFica(p, precos, fica, hoje))
                {
                    if (p.VigenteDe >= hoje) p.CorrigirNoMesmoDia(Autor, Agora);
                    else p.Encerrar(hoje.AddDays(-1), Autor, Agora);
                    historico++;
                }

                p.JuntarConvenio(sai, fica);
            }

            var tabela = await Dados.ListarAsync(Dados.Consultar<PrecoDeProcedimento>().Where(p => p.ConvenioId == sai || p.ConvenioId == fica), ct).ConfigureAwait(false);
            foreach (var p in tabela.Where(p => p.ConvenioId == sai).ToList())
            {
                if (Aberto(p.VigenteAte, hoje) && ConflitaNoQueFica(p, tabela, fica, hoje))
                {
                    p.Encerrar(new[] { hoje.AddDays(-1), p.VigenteDe }.Max(), Autor, Agora);
                    historico++;
                }

                p.JuntarConvenio(sai, fica);
            }

            // 3. O resto passa como está.
            var naForma = await PassarOsHorariosAsync(sai, fica, ficaEhOperadoraAns, ct).ConfigureAwait(false);
            foreach (var c in await Dados.ListarAsync(Dados.Consultar<CarteirinhaDoPaciente>().Where(c => c.ConvenioId == sai), ct).ConfigureAwait(false)) c.JuntarConvenio(sai, fica);
            foreach (var g in await Dados.ListarAsync(Dados.Consultar<Guia>().Where(g => g.ConvenioId == sai), ct).ConfigureAwait(false)) g.JuntarConvenio(sai, fica);
            foreach (var x in await Dados.ListarAsync(Dados.Consultar<AutorizacaoDoAgendamento>().Where(x => x.ConvenioId == sai), ct).ConfigureAwait(false)) x.JuntarConvenio(sai, fica);
            foreach (var r in await Dados.ListarAsync(Dados.Consultar<RegraDeRepasse>().Where(r => r.ConvenioId == sai), ct).ConfigureAwait(false)) r.JuntarConvenio(sai, fica);

            // 4. O que sai: encerrado hoje, com o nome que diz para onde foi (o cadastro fica, sem apagar nada).
            par.Sai.Encerrar(hoje);
            par.CadastroQueSai.DefinirIdentificacao(NomeDoJuntado(nomeQueSai, nomeQueFica), par.CadastroQueSai.NomeFantasia, par.CadastroQueSai.Documento);

            Auditar("convenio.juntado", nameof(ConvenioDeFaturamento), fica,
                $"{nomeQueSai} juntado em {nomeQueFica}: {previa.Precos} preço(s) ({historico} ao histórico, fica o de {nomeQueFica}), {previa.Agendamentos} agendamento(s), "
                + $"{previa.Carteirinhas} carteirinha(s), {previa.Guias} guia(s), {previa.Autorizacoes} autorização(ões), {previa.RegrasDeRepasse} regra(s) de repasse; "
                + (naForma.Count == 0 ? string.Empty : $"{naForma.Count} horário(s) ainda aberto(s) {(ficaEhOperadoraAns ? "passam a ir pela guia" : "passam a particular pela tabela dele")}; ")
                + $"{nomeQueSai} encerrado em {hoje:dd/MM/yyyy}");
            Auditar("convenio.encerrado", nameof(ConvenioDeFaturamento), sai, $"Convênio {nomeQueSai} encerrado: juntado em {nomeQueFica}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            await AlinharAsContasAsync(naForma, hoje, ct).ConfigureAwait(false);
            await aberta.ConfirmarAsync(ct).ConfigureAwait(false);
        }, ct);
}

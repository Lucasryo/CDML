using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v109 (dono, 03/12/2026: "precisa acrescentar procedimento"). A recepção acrescenta, na linha de hoje, o procedimento a mais que o
/// paciente quer fazer e pagar. Uma regra só, a do extra do médico:
/// <list type="bullet">
/// <item>grava um <see cref="ProcedimentoNoAtendimento"/> do agendamento, sem atendimento clínico (a recepção não escreve no
///   atendimento do médico; ele vê o item e não o tira);</item>
/// <item>lança na conta do EXTRA (<see cref="ServicoDoBalcao.ChaveDoExtra"/>) no mesmo salvar: cria, ou soma na que ainda não tem
///   pagamento, com o ajuste de origem <see cref="ProcedimentosACobrar.Origem"/>; é esse registro que impede a finalização de cobrar
///   de novo. Recibo e caixa saem separados da consulta;</item>
/// <item>convênio: o procedimento a mais é sempre particular (o extra é do paciente; não entra na guia);</item>
/// <item>tirar: só o que a recepção pôs, com motivo e antes de receber; depois, só por estorno.</item>
/// </list>
/// </summary>
public sealed class ServicoDosProcedimentosNoBalcao(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDosProcedimentosNoBalcao
{
    public async Task<AcrescimoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.ReceberNoBalcao);
        if (await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false) is not { } a) return null;
        var paciente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == a.PacienteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "Paciente";
        var profissional = await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, a.ProfissionalId, ct).ConfigureAwait(false);
        var extra = await ExtraAsync(a.Id, rastrear: false, ct).ConfigureAwait(false);
        var opcoes = (await OpcoesAsync(a, ct).ConfigureAwait(false)).Select(o => new ProcedimentoParaAcrescentar(o.Id, o.Codigo, o.Descricao, o.Preco.Valor)).ToList();
        var feitos = await Dados.ListarAsync(Dados.Ler<ProcedimentoNoAtendimento>().Where(p => p.AgendamentoId == a.Id && p.Ativo).OrderBy(p => p.MarcadoEm), ct).ConfigureAwait(false);
        var podeTirar = extra is null || Recebido(extra) == 0m;
        var tabela = a.TabelaDoConvenioId is { } t
            ? ConvenioSemTiss.Etiqueta(await Dados.PrimeiroAsync(
                from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == t) join c in Dados.Ler<Contraparte>() on cv.ContraparteId equals c.Id select c.Nome, ct).ConfigureAwait(false) ?? "cartão")
            : "Particular";
        // v118 (Q10): o que a clínica deve ao paciente em outras contas (a do próprio extra já abate sozinha ao acrescentar).
        var extraId = extra?.Id;
        var deve = await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.ContraparteId == a.PacienteId && t.Natureza == NaturezaDoTitulo.Receber
            && t.CanceladoEm == null && t.ADevolver > 0 && t.Id != extraId).Select(t => t.ADevolver), ct).ConfigureAwait(false);
        return new AcrescimoNaTela(a.Id, paciente, profissional, a.ConvenioId is not null, tabela, await BloqueioAsync(a, ct).ConfigureAwait(false), PodeMudarValor(), opcoes,
            feitos.Select(p => new ProcedimentoJaAcrescentado(p.Id, p.Descricao, p.Quantidade, p.Valor, p.MarcadoPorNome, p.MarcadoEm, p.AcrescentadoNaRecepcao, p.MotivoDoValor,
                p.AcrescentadoNaRecepcao && podeTirar)).ToList(),
            extra?.Parcelas.Sum(p => p.Saldo), deve.Sum(v => v ?? 0m));
    }

    public Task<Resultado<decimal>> AcrescentarAsync(AcrescimoInformado pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            if (await PadroesDoPrimeiroUso.GarantirDoBalcaoAsync(Dados, Autor, Agora, Hoje, Trilha, gaveta: false, ct).ConfigureAwait(false))
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }

            var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == pedido.AgendamentoId), "Atendimento não encontrado: recarregue a fila.", null, ct).ConfigureAwait(false);
            var extra = await ExtraAsync(a.Id, rastrear: true, ct).ConfigureAwait(false);
            if (await BloqueioAsync(a, ct).ConfigureAwait(false) is { } bloqueio) throw new RegraVioladaException(bloqueio, "procedimento");
            var opcao = (await OpcoesAsync(a, ct).ConfigureAwait(false)).FirstOrDefault(o => o.Id == pedido.OpcaoId)
                ?? throw new RegraVioladaException("Este procedimento não vale hoje para este atendimento: escolha de novo na lista.", "procedimento");
            var preco = opcao.Preco;
            if (pedido.ValorUnitario is { } v && v != preco.Valor && !PodeMudarValor())
            {
                throw new SemPermissaoException("Mudar o valor da tabela pede a permissão de cobrar fora da tabela: peça à gerência.");
            }

            var p = ProcedimentoNoAtendimento.AcrescentarNaRecepcao(a, preco, opcao.Descricao, opcao.Codigo, pedido.Quantidade, pedido.ValorUnitario, pedido.Motivo, Autor, Agora);
            Dados.Adicionar(p);
            var item = $"{p.Descricao}{(p.Quantidade > 1 ? $" × {p.Quantidade}" : string.Empty)}";
            Auditar("recepcao.procedimento", nameof(Agendamento), a.Id,
                $"Procedimento acrescentado na recepção: {item}, {Moeda(p.Valor)}{(p.MotivoDoValor is null ? string.Empty : $" (fora da tabela, que diz {Moeda(preco.Valor)} cada)")}",
                p.MotivoDoValor);
            await ConferirPeriodoAsync(Hoje, "procedimento", ct).ConfigureAwait(false);
            if (extra is not null)
            {
                // O que havia "a devolver" neste extra paga primeiro o procedimento novo; o resto soma na conta.
                var daDevolucao = Math.Min(extra.ADevolver ?? 0m, p.Valor);
                if (daDevolucao > 0) extra.MarcarADevolver(extra.ADevolver - daDevolucao);
                if (p.Valor - daDevolucao is > 0 and var soma)
                {
                    Dados.Adicionar(extra.Parcelas.Count == 1 ? extra.DevolverAoValor(soma, Hoje, extra.Competencia, ProcedimentosACobrar.Origem, a.Id, item, Autor, Agora)
                        : extra.SomarNaUltimaParcela(soma, Hoje, extra.Competencia, ProcedimentosACobrar.Origem, a.Id, item, Autor, Agora));
                }

                var descricao = $"{extra.Descricao}, {item}";
                if (descricao.Length <= 300) extra.DefinirDescricao(descricao, extra.Documento);
                Auditar("titulo.valor", nameof(Titulo), extra.Id, $"Procedimento acrescentado na recepção somado ao extra: +{Moeda(p.Valor)} ({item})");
            }
            else
            {
                var categoria = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico).Select(c => c.CategoriaDaReceitaId), ct)
                    .ConfigureAwait(false) ?? throw new RegraVioladaException(
                        "A categoria da receita do particular está desativada: escolha outra em Configuração › Primeira configuração › Pagamento e caixa.", "procedimento");
                await ValidacaoDeCadastros.ConferirAsync(Dados, NaturezaDoTitulo.Receber, a.PacienteId, categoria, null, ct).ConfigureAwait(false);
                var referente = $"Extra do atendimento de {a.Data:dd/MM/yyyy}: {item}";
                extra = Titulo.Criar(NaturezaDoTitulo.Receber, a.PacienteId, referente, null, categoria, a.Data, [new ParcelaPlanejada(p.Valor, Hoje, Hoje)], null, null,
                    OrigemDoTitulo.Atendimento, Autor, Agora, ServicoDoBalcao.ChaveDoExtra(a.Id));
                Dados.Adicionar(extra);
                Auditar("titulo.lancado", nameof(Titulo), extra.Id, $"Conta do extra lançada na recepção (procedimento acrescentado): {referente}, {Moeda(p.Valor)}");
            }

            var aReceber = extra.Parcelas.Sum(x => x.Saldo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return aReceber;
        }, ct);

    public Task<Resultado> TirarAsync(Guid agendamentoId, Guid procedimentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, async () =>
        {
            var p = await ObterAsync(Dados.Consultar<ProcedimentoNoAtendimento>().Where(x => x.Id == procedimentoId && x.AgendamentoId == agendamentoId),
                "Procedimento não encontrado: recarregue a tela.", "procedimento", ct).ConfigureAwait(false);
            var extra = await ExtraAsync(agendamentoId, rastrear: true, ct).ConfigureAwait(false);
            if (p.AcrescentadoNaRecepcao && p.Ativo && extra is not null && Recebido(extra) != 0m)
            {
                throw new RegraVioladaException("O extra já foi recebido: para desfazer, devolva o pagamento pelo recibo e depois tire o procedimento.", "procedimento");
            }

            p.RemoverNaRecepcao(motivo, Autor, Agora);
            var m = p.MotivoDaRemocao!;
            Auditar("recepcao.procedimento-removido", nameof(Agendamento), agendamentoId, $"Procedimento acrescentado na recepção tirado: {p.Descricao} × {p.Quantidade}, {Moeda(p.Valor)}", m);
            if (extra is not null)
            {
                await ConferirPeriodoAsync(Hoje, "procedimento", ct).ConfigureAwait(false);
                if (extra.ValorTotal <= p.Valor)
                {
                    extra.Cancelar(m, Autor, Agora);
                    extra.LiberarChaveDeOrigem();
                    Auditar("titulo.cancelado", nameof(Titulo), extra.Id, $"Conta do extra cancelada: o procedimento acrescentado foi tirado ({p.Descricao})", m);
                }
                else
                {
                    Dados.Adicionar(extra.AbaterDoValor(p.Valor, Hoje, extra.Competencia, ProcedimentosACobrar.Origem, agendamentoId, m, Autor, Agora));
                    Auditar("titulo.valor", nameof(Titulo), extra.Id, $"Procedimento tirado do extra: -{Moeda(p.Valor)} ({p.Descricao})", m);
                }
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>
    /// v114 (dono, 05/12/2026: "nada pendente"): em qualquer dia e em qualquer situação viva, também depois da saída e com o extra já
    /// recebido (a diferença fica a receber). Só não: cancelado, falta e mês fechado.
    /// </summary>
    private async Task<string?> BloqueioAsync(Agendamento a, CancellationToken ct)
    {
        if (!a.Vivo) return "Horário cancelado ou com falta: não há procedimento a acrescentar.";
        var (ano, mes) = (a.Data.Year, a.Data.Month);
        return await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(x => x.Ano == ano && x.Mes == mes && x.ReabertoEm == null), ct).ConfigureAwait(false)
            ? $"O mês de {a.Data:MM/yyyy} já está fechado no Financeiro: peça ao financeiro para reabrir o mês em Fechamento do mês."
            : null;
    }

    private bool PodeMudarValor() => Usuario.Pode(PermissoesDaRecepcao.CobrarForaDaTabela) || Usuario.Pode(PermissoesDaRecepcao.AjustarValorDoAtendimento);

    private static decimal Recebido(Titulo t) => t.Parcelas.Sum(p => p.ValorBaixado);

    /// <summary>Uma opção da lista: o serviço (ou o procedimento com código) e o preço que vale para este horário hoje.</summary>
    private sealed record Opcao(Guid Id, PrecoDoParticular Preco, string Descricao, string? Codigo);

    /// <summary>
    /// A lista de Serviços e preços para este horário, com a regra única do preço (<see cref="ContaDoAgendamento.PrecoPeloCatalogoAsync"/>:
    /// o tipo de atendimento, a tabela do particular ou a do cartão sem ANS do horário, e a exceção do profissional): cada serviço ativo
    /// feito na clínica que tem preço; e os procedimentos com código da tabela que não são serviço (os do consultório).
    /// </summary>
    private async Task<IReadOnlyList<Opcao>> OpcoesAsync(Agendamento a, CancellationToken ct)
    {
        var tabela = a.TabelaDoConvenioId;
        var tipos = (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo), ct).ConfigureAwait(false)).Where(t => !t.ForaDoSistema).ToList();
        var naturezas = tipos.Select(t => t.Natureza).Distinct().ToList();
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => naturezas.Contains(p.Tipo) || p.CodigoDoProcedimento != null), ct).ConfigureAwait(false);
        var opcoes = new List<Opcao>();
        foreach (var t in tipos)
        {
            if (await ContaDoAgendamento.PrecoPeloCatalogoAsync(Dados, precos.Where(p => p.Tipo == t.Natureza).ToList(), t.Natureza, t.CodigoDoProcedimento, a.ProfissionalId,
                    Hoje, t.Id, tabela, ct).ConfigureAwait(false) is { Valor: > 0 } preco)
            {
                opcoes.Add(new Opcao(t.Id, preco, t.Nome, t.CodigoDoProcedimento ?? preco.CodigoDoProcedimento));
            }
        }

        var codigos = opcoes.Where(o => o.Codigo is not null).Select(o => o.Codigo).ToHashSet(StringComparer.Ordinal);
        opcoes.AddRange(RegrasDosProcedimentos.Opcoes(precos, a.ProfissionalId, Hoje, tabela).Where(p => !codigos.Contains(p.CodigoDoProcedimento))
            .Select(p => new Opcao(p.Id, p, p.Descricao, p.CodigoDoProcedimento)));
        return [.. opcoes.OrderBy(o => o.Descricao, StringComparer.Create(PtBr, true))];
    }

    private Task<Titulo?> ExtraAsync(Guid agendamentoId, bool rastrear, CancellationToken ct)
    {
        var chave = ServicoDoBalcao.ChaveDoExtra(agendamentoId);
        return Dados.PrimeiroAsync((rastrear ? Dados.Consultar<Titulo>() : Dados.Ler<Titulo>()).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null), ct);
    }
}

using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

/// <summary>
/// O passo "Valores e repasse" do cadastro do profissional (rodada v88, contrato em Shared/CDML/guias-v88/CONTRATOS.md). Não tem
/// regra própria: o preço é a Tabela do particular (<see cref="TabelaDoParticular.PrecoPara"/>, vigência nova a cada mudança) e o
/// repasse é a <see cref="RegraDeRepasse"/> padrão do profissional (sem procedimento, sem convênio, sem tipo; só o particular).
/// <see cref="GravarAsync"/> salva uma vez, sem transação própria: a Clínica a chama dentro da transação do "Cadastrar".
/// </summary>
public sealed class GravacaoDosValoresDoProfissional(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IGravacaoDosValoresDoProfissional
{
    public const string CampoDaConsulta = "precoDaConsulta";
    public const string CampoDoRetorno = "precoDoRetorno";
    public const string CampoDoTipo = "tipoDoRepasse";
    public const string CampoDoValor = "valorDoRepasse";

    private const string PermissaoDoPreco = PermissoesDoParticular.ConfigurarTabelaDoParticular;
    private const string PermissaoDoRepasse = PermissoesDoFinanceiro.ConfigurarRepasses;

    public async Task<ValoresDoProfissional> LerAsync(Guid? profissionalId, string? especialidade, CancellationToken ct = default)
    {
        decimal? consulta = null, retorno = null;
        if (Usuario.Pode(PermissaoDoPreco))
        {
            var precos = await PrecosAsync(ct).ConfigureAwait(false);
            consulta = Vigente(precos, TipoDeAgendamento.Consulta, profissionalId, especialidade)?.Valor;
            retorno = Vigente(precos, TipoDeAgendamento.Retorno, profissionalId, especialidade)?.Valor;
        }

        RegraDeRepasse? padrao = null;
        if (profissionalId is { } id && Usuario.Pode(PermissaoDoRepasse))
        {
            padrao = RepassePadrao(await RegrasAsync(id, ct).ConfigureAwait(false), Hoje);
        }

        return new ValoresDoProfissional(consulta, retorno, padrao?.Tipo, padrao?.Valor);
    }

    public async Task<Resultado> GravarAsync(Guid profissionalId, string? especialidade, ValoresDoProfissional valores, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(valores);
        var mexeNoPreco = valores.PrecoDaConsulta is not null || valores.PrecoDoRetorno is not null;
        var mexeNoRepasse = valores.TipoDoRepasse is not null || valores.ValorDoRepasse is not null;
        if (!mexeNoPreco && !mexeNoRepasse)
        {
            return Resultado.Ok(); // "Pular": nada a gravar, nada a pedir
        }

        return await ExecutarAsync(mexeNoPreco ? PermissaoDoPreco : PermissaoDoRepasse, async () =>
        {
            if (profissionalId == Guid.Empty)
            {
                throw new RegraVioladaException("Escolha o profissional.", "profissional");
            }

            if (mexeNoPreco && mexeNoRepasse)
            {
                Exigir(PermissaoDoRepasse);
            }

            Conferir(valores, mexeNoRepasse);
            var mudou = false;
            if (mexeNoPreco)
            {
                var precos = await PrecosAsync(ct).ConfigureAwait(false);
                mudou |= GravarPreco(precos, TipoDeAgendamento.Consulta, valores.PrecoDaConsulta, profissionalId, especialidade);
                mudou |= GravarPreco(precos, TipoDeAgendamento.Retorno, valores.PrecoDoRetorno, profissionalId, especialidade);
            }

            if (mexeNoRepasse)
            {
                mudou |= await GravarRepasseAsync(profissionalId, valores.TipoDoRepasse!.Value, valores.ValorDoRepasse!.Value, ct).ConfigureAwait(false);
            }

            if (mudou)
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
        }, ct).ConfigureAwait(false);
    }

    /// <summary>O formato, antes de tocar em qualquer coisa: um campo errado recusa tudo (nada fica pela metade).</summary>
    private static void Conferir(ValoresDoProfissional v, bool mexeNoRepasse)
    {
        foreach (var (valor, campo, nome) in new[] { (v.PrecoDaConsulta, CampoDaConsulta, "da consulta"), (v.PrecoDoRetorno, CampoDoRetorno, "do retorno") })
        {
            if (valor is { } p && (p < 0 || !Dinheiro.TemDuasCasas(p)))
            {
                throw new RegraVioladaException($"Informe o preço {nome} (zero ou mais, duas casas).", campo);
            }
        }

        if (!mexeNoRepasse)
        {
            return;
        }

        if (v.TipoDoRepasse is not { } t || !Enum.IsDefined(t))
        {
            throw new RegraVioladaException("Escolha se o repasse é em % ou em R$ por atendimento.", CampoDoTipo);
        }

        if (v.ValorDoRepasse is not { } r || r <= 0 || !Dinheiro.TemDuasCasas(r))
        {
            throw new RegraVioladaException(t == TipoDeRepasse.Percentual
                ? "Informe o percentual do repasse (maior que zero, até duas casas)."
                : "Informe o valor do repasse por atendimento (maior que zero, duas casas).", CampoDoValor);
        }

        if (t == TipoDeRepasse.Percentual && r > 100m)
        {
            throw new RegraVioladaException("O percentual de repasse vai até 100%.", CampoDoValor);
        }
    }

    private bool GravarPreco(List<PrecoDoParticular> precos, TipoDeAgendamento tipo, decimal? valor, Guid profissionalId, string? especialidade)
    {
        if (valor is not { } novoValor)
        {
            return false;
        }

        var vigente = Vigente(precos, tipo, profissionalId, especialidade);
        if (vigente?.Valor == novoValor)
        {
            return false; // "usar este"
        }

        // A chave: a do preço que vale hoje, se é dele ou da especialidade; senão a da especialidade (ou dele, sem especialidade).
        var doProfissional = vigente is { ProfissionalId: not null } || string.IsNullOrWhiteSpace(especialidade);
        Guid? prof = doProfissional ? profissionalId : null;
        var esp = doProfissional ? null : especialidade!.Trim();
        var abertos = precos.Where(p => p.MesmaChave(tipo, null, prof, esp) && (p.VigenteAte is null || p.VigenteAte >= Hoje)).ToList();
        // Preço que começou hoje (ou marcado para depois) não se sobrepõe: o novo vale a partir do dia seguinte ao início dele.
        var inicio = abertos.Count == 0 ? Hoje : new[] { Hoje, abertos.Max(p => p.VigenteDe).AddDays(1) }.Max();
        var nome = tipo == TipoDeAgendamento.Retorno ? "Retorno" : "Consulta";
        var descricao = abertos.OrderByDescending(p => p.VigenteDe).FirstOrDefault()?.Descricao ?? (esp is null ? nome : $"{nome} · {esp}");
        var novo = PrecoDoParticular.Criar(tipo, null, prof, descricao, novoValor, inicio, Autor, Agora, esp);
        foreach (var aberto in abertos)
        {
            aberto.EncerrarAntesDe(inicio, Autor, Agora);
        }

        Dados.Adicionar(novo);
        precos.Add(novo);
        Auditar("particular.preco-incluido", nameof(PrecoDoParticular), novo.Id,
            $"Preço do particular (cadastro do profissional): {novo.Descricao}, {Moeda(novoValor)} a partir de {inicio:dd/MM/yyyy}"
            + (abertos.Count > 0 ? $" (o anterior, de {Moeda(abertos[0].Valor)}, vale até {inicio.AddDays(-1):dd/MM/yyyy})" : string.Empty));
        return true;
    }

    private async Task<bool> GravarRepasseAsync(Guid profissionalId, TipoDeRepasse tipo, decimal valor, CancellationToken ct)
    {
        var regras = await Dados.ListarAsync(Dados.Consultar<RegraDeRepasse>().Where(r => r.ProfissionalId == profissionalId), ct).ConfigureAwait(false);
        if (RepassePadrao(regras, Hoje) is { } atual && atual.Tipo == tipo && atual.Valor == valor)
        {
            return false;
        }

        var nova = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(profissionalId, null, null, null, tipo, valor, BaseDoRepasse.Recebido, Hoje, OrigemDaRegra.Particular), Autor, Agora);
        // A regra padrão do particular que ainda vale (ou começaria depois) fecha antes de hoje; a de "todas" e as por tipo seguem.
        foreach (var velha in regras.Where(r => r.TemOMesmoAlcance(profissionalId, null, null, OrigemDaRegra.Particular) && r.ValeApartirDe(Hoje)))
        {
            velha.Encerrar(velha.VigenteDe > Hoje ? velha.VigenteDe.AddDays(-1) : Hoje.AddDays(-1), Autor, Agora);
            Auditar("repasse.regra.encerrada", nameof(RegraDeRepasse), velha.Id, $"Regra de repasse padrão ({velha.EmFrase()}) encerrada no cadastro do profissional");
        }

        Dados.Adicionar(nova);
        Auditar("repasse.regra.incluida", nameof(RegraDeRepasse), nova.Id, $"Regra de repasse padrão: {nova.EmFrase()}, a partir de {Hoje:dd/MM/yyyy} (cadastro do profissional)");
        return true;
    }

    /// <summary>O preço que vale hoje para a consulta (ou o retorno) dele, sem código nem tipo de atendimento: o que o balcão cobraria.</summary>
    private PrecoDoParticular? Vigente(IEnumerable<PrecoDoParticular> precos, TipoDeAgendamento tipo, Guid? profissionalId, string? especialidade) =>
        TabelaDoParticular.PrecoPara(precos, tipo, null, profissionalId ?? Guid.Empty, Hoje, string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim());

    /// <summary>A regra padrão: sem procedimento, convênio nem tipo, vigente na data; a do particular vence a de "todas".</summary>
    public static RegraDeRepasse? RepassePadrao(IEnumerable<RegraDeRepasse> regras, DateOnly data) => regras
        .Where(r => r.VigenteEm(data) && r.Origem != OrigemDaRegra.Convenio && r.ConvenioId is null && r.CodigoDoProcedimento is null
            && r.TipoDoAtendimento is null && r.TipoDeAtendimentoId is null)
        .OrderByDescending(r => r.Especificidade).ThenByDescending(r => r.VigenteDe).FirstOrDefault();

    private Task<List<PrecoDoParticular>> PrecosAsync(CancellationToken ct) =>
        Dados.ListarAsync(Dados.Consultar<PrecoDoParticular>().Where(p => p.CodigoDoProcedimento == null && p.TipoDeAtendimentoId == null && p.ConvenioId == null
            && (p.Tipo == TipoDeAgendamento.Consulta || p.Tipo == TipoDeAgendamento.Retorno)), ct);

    private Task<List<RegraDeRepasse>> RegrasAsync(Guid profissionalId, CancellationToken ct) =>
        Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == profissionalId), ct);
}

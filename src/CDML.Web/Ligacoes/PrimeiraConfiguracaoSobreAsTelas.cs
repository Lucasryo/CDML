using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Entrada.Sessao;

namespace CDML.Web.Ligacoes;

/// <summary>
/// Os fatos da primeira configuração, lidos dos MESMOS contratos que as telas de Cadastros usam (dados da clínica,
/// profissionais, salas, grade, tabela do particular, contas, usuários). Só junta e conta: quando um passo está pronto quem
/// decide é <see cref="RoteiroDaPrimeiraConfiguracao"/>. Como fala com os contratos das telas, vale igual no real e na prévia.
/// Uma leitura que falha (ou que a pessoa não pode fazer) vira "não lido" naquele passo, sem apagar os outros.
/// </summary>
public sealed partial class PrimeiraConfiguracaoSobreAsTelas(IUsuarioAtual usuario, ILogger<PrimeiraConfiguracaoSobreAsTelas> log,
    IIntegracoesDaClinica? integracoes = null, IProfissionaisDaClinica? profissionais = null, IFilaNaTela? fila = null,
    IAgendaNaTela? agenda = null, ITabelaDoParticularNaTela? particular = null, ICadastros? cadastros = null,
    EscopoDeOperacao? operacao = null, CDML.Aplicacao.Financeiro.Nfse.IServicoDaNfse? nfse = null,
    CDML.Aplicacao.Recursos.IAdministracaoDeRecursos? recursos = null, IEspecialidadesNaTela? especialidades = null) : IPrimeiraConfiguracao
{
    public async Task<RoteiroAvaliado> AvaliarAsync(CancellationToken ct = default)
    {
        // Em sequência, de propósito: cada contrato abre o próprio escopo, mas leitura composta não corre em paralelo (licoes §6).
        var clinica = await LerAsync("dados da clínica", async () => integracoes is null ? null : CamposQueFaltam((await integracoes.LerAsync(ct)).Clinica), ct);
        var lista = await LerAsync("profissionais", async () => profissionais is null ? null : await profissionais.ListarAsync(false, ct), ct);
        var salas = await LerAsync("salas", async () => fila is null ? (int?)null : (await fila.SalasAsync(ct)).Count(s => s.Ativa), ct);
        var semGrade = await LerAsync("grade", async () => agenda is null ? (int?)null : (await agenda.ProfissionaisAsync(ct)).Count(p => !p.Configurada), ct);
        var tabela = await LerAsync("tabela do particular", async () => particular is null ? null : await particular.LerAsync(ct), ct);
        var caixa = await LerAsync("contas", async () => cadastros is null ? (bool?)null
            : (await cadastros.ContasAsync(ct)).Any(c => c.Ativa && c.Tipo == TipoDeContaFinanceira.Caixa), ct);
        var planoVazio = await LerAsync("plano de contas", async () => cadastros is null ? (bool?)null : (await cadastros.CategoriasAsync(ct)).Count == 0, ct);
        var outros = await LerAsync("usuários", () => OutrosUsuariosAsync(ct), ct);
        var pix = await LerAsync("chave PIX", async () => integracoes is null ? (bool?)null : !string.IsNullOrWhiteSpace((await integracoes.LerAsync(ct)).Pix.Chave), ct);
        var aLigar = await LerAsync("especialidades a ligar", async () => especialidades is null ? (int?)null : (await especialidades.ListarAsync(false, ct)).Count(e => e.FaltaLigar), ct);
        var notaFiscal = await LerAsync("NFS-e", async () => nfse is null ? (bool?)null : (await nfse.ConfiguracaoAsync(ct)).Configurada, ct);
        var oQueUsa = usuario.Pode(PermissoesDoAcesso.ConfigurarRecursos) ? await LerAsync("o que a clínica usa", () => OQueUsaRespondidoAsync(ct), ct) : null;

        return RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica(
            clinica,
            lista?.Count,
            lista?.Count(p => string.IsNullOrWhiteSpace(p.NumeroNoConselho) || string.IsNullOrWhiteSpace(p.Especialidade)),
            salas,
            semGrade,
            tabela?.Precos.Count(p => p.Vigente),
            caixa,
            tabela is null ? null : FormasQueFaltam(tabela.Contas),
            outros,
            usuario.Pode(PermissoesDoAcesso.Gerenciar),
            planoVazio,
            pix,
            notaFiscal,
            tabela is null ? null : ContaPorPadrao(tabela.Contas),
            oQueUsa,
            aLigar));
    }

    /// <summary>Os campos que vão para os documentos impressos e os recibos, na ordem da tela de dados da clínica.</summary>
    public static IReadOnlyList<string> CamposQueFaltam(DadosDaClinica c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new (string? Valor, string Nome)[]
            {
                (c.NomeDeExibicao, "o nome da clínica"), (c.RazaoSocial, "a razão social"), (c.Cnpj, "o CNPJ"), (c.Endereco, "o endereço"), (c.Telefone, "o telefone"),
            }
            .Where(x => string.IsNullOrWhiteSpace(x.Valor)).Select(x => x.Nome).ToList();
    }

    /// <summary>A conta do PIX que o padrão do primeiro uso escolheu e ninguém conferiu (o nome), ou nula.</summary>
    public static string? ContaPorPadrao(CDML.Aplicacao.Recepcao.ContasDoBalcao c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return c.AlteradaPor == PadroesDoPrimeiroUso.NomeDoAutorDoPadrao && c.ContaDoPixId is { } id
            ? c.Contas.FirstOrDefault(x => x.Id == id)?.Rotulo ?? PadroesDoPrimeiroUso.NomeDaContaDeRecebimentos
            : null;
    }

    public static IReadOnlyList<string> FormasQueFaltam(CDML.Aplicacao.Recepcao.ContasDoBalcao c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new (Guid? Valor, string Nome)[]
            {
                (c.ContaDoPixId, "a conta do PIX"), (c.ContaDosCartoesId, "a conta dos cartões"), (c.CategoriaDaReceitaId, "a categoria da receita"),
            }
            .Where(x => x.Valor is null).Select(x => x.Nome).ToList();
    }

    /// <summary>
    /// "O que a clínica usa?" respondido: a regra do ambiente existe numa das chaves principais. Uma consulta só (v98: antes era o
    /// detalhe inteiro de cada chave, com perfis, usuários e trilha, 14 vezes a cada troca de tela).
    /// </summary>
    private async Task<bool?> OQueUsaRespondidoAsync(CancellationToken ct)
    {
        if (recursos is null) return null;
        var comRegraNoAmbiente = await recursos.ComRegraNoAmbienteAsync(ct);
        return CDML.Aplicacao.Recursos.OQueAClinicaUsa.Respondida(
            CDML.Aplicacao.Recursos.OQueAClinicaUsa.Usos.Select(u => u.Principal).Where(comRegraNoAmbiente.Contains).ToList());
    }

    /// <summary>Quantas pessoas ativas entram além do Master: só o número, lido também por quem não administra acessos (o Gerente).</summary>
    private async Task<int?> OutrosUsuariosAsync(CancellationToken ct)
    {
        if (operacao is null) return null;
        await using var escopo = operacao.Abrir();
        return await escopo.ServiceProvider.GetRequiredService<ServicoDeUsuarios>().PessoasDaEquipeAtivasAsync(ct);
    }

    private async Task<T?> LerAsync<T>(string oque, Func<Task<T?>> ler, CancellationToken ct)
    {
        try
        {
            return await ler();
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is not OutOfMemoryException)
        {
            NaoLeu(log, e, oque);
            return default;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Primeira configuração: não consegui ler {Oque}.")]
    private static partial void NaoLeu(ILogger logger, Exception erro, string oque);
}

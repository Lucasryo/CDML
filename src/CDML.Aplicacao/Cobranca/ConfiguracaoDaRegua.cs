using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca;

/// <summary>O que a tela manda para criar ou alterar uma etapa.</summary>
/// <param name="Dias">Negativo é antes do vencimento; 0 no dia; positivo depois.</param>
/// <param name="Html">Opcional: sem ele, o HTML do e-mail sai do texto.</param>
public sealed record DadosDaEtapa(
    string Nome,
    int Dias,
    CanalDeCobranca Canal,
    string Assunto,
    string Texto,
    string TextoCurto,
    string? Html = null)
{
    public ModeloDeMensagem Modelo() => new(Assunto, Texto, TextoCurto, Html);
}

public sealed record EtapaVisao(
    Guid Id,
    string Nome,
    int Dias,
    string Quando,
    CanalDeCobranca Canal,
    bool Ligada,
    string Assunto,
    string Texto,
    string? Html,
    string TextoCurto,
    IReadOnlyList<string> AvisosDeTom);

/// <summary>A régua como a tela de configuração mostra.</summary>
/// <param name="EmailConfigurado">Falso: as etapas por e-mail ficam registradas como "e-mail não configurado".</param>
/// <param name="Pendencias">O que impede ou limita a régua agora, em frases para a tela (dados da clínica, e-mail).</param>
public sealed record ReguaVisao(
    Guid Id,
    string Nome,
    bool Ligada,
    TimeOnly InicioDoEnvio,
    TimeOnly FimDoEnvio,
    int ToleranciaEmDias,
    int MaximoPorSemana,
    bool EmailConfigurado,
    IReadOnlyList<string> Pendencias,
    IReadOnlyList<EtapaVisao> Etapas,
    IReadOnlyList<string> Variaveis,
    bool EmailSoEmArquivo = false);

/// <summary>A prévia de um modelo com dados fictícios, com os erros (impedem salvar) e os avisos de tom.</summary>
public sealed record PreviaDaMensagem(
    string Assunto,
    string Texto,
    string Html,
    string TextoCurto,
    IReadOnlyList<string> Erros,
    IReadOnlyList<string> AvisosDeTom);

/// <summary>A configuração da régua pelo gestor. Cada mudança grava com trilha, no mesmo salvamento.</summary>
public sealed class ConfiguracaoDaRegua(
    IRepositorioDaCobranca repositorio,
    IDadosDaClinicaParaCobranca dadosDaClinica,
    IEnvioDeEmail email,
    IUsuarioAtual usuario,
    IRelogio relogio,
    IModoDoEmail? modoDoEmail = null)
{
    private bool SoEmArquivo => email.Configurado && modoDoEmail is { EntregaDeVerdade: false };

    public async Task<ReguaVisao> ObterAsync(CancellationToken ct = default) =>
        Visao(await ExecutorDaRegua.ReguaDaInstalacaoAsync(repositorio, relogio, ct), email.Configurado, await dadosDaClinica.ObterAsync(ct), SoEmArquivo);

    /// <summary>Prévia com dados fictícios. Não grava nada e não pede permissão.</summary>
    public async Task<PreviaDaMensagem> PreviaAsync(DadosDaEtapa dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var modelo = dados.Modelo();
        var clinica = await dadosDaClinica.ObterAsync(ct);
        var pronta = MontadorDeEnvios.ComIdentificacao(modelo.Renderizar(ValoresDaMensagem.DaPrevia(clinica.Nome, clinica.Telefone, relogio.Hoje)), clinica);
        return new PreviaDaMensagem(pronta.Assunto, pronta.Texto, pronta.Html, pronta.TextoCurto, modelo.Validar(), modelo.AvisosDeTom());
    }

    public Task<ResultadoDaCobranca> LigarAsync(bool ligada, CancellationToken ct = default) =>
        AlterarAsync(ligada ? "Régua ligada" : "Régua desligada", null, regua =>
        {
            if (ligada)
            {
                regua.Ligar();
                return SoEmArquivo
                    ? "Régua ligada em homologação: o e-mail está em modo arquivo, e as etapas por e-mail são gravadas em arquivo, sem sair ao paciente."
                    : email.Configurado
                    ? "Régua ligada. Os envios começam no próximo horário de envio em dia útil."
                    : "Régua ligada. O e-mail ainda não está configurado: as etapas por e-mail ficam registradas como \"e-mail não configurado\" até ele ser ligado.";
            }

            regua.Desligar();
            return "Régua desligada. Nada novo sai; o que já está na lista da equipe continua lá.";
        }, ct);

    public Task<ResultadoDaCobranca> DefinirHorarioAsync(TimeOnly inicio, TimeOnly fim, CancellationToken ct = default) =>
        AlterarAsync("Horário da régua alterado", null, regua =>
        {
            regua.DefinirHorario(inicio, fim);
            return $"Horário salvo: das {inicio:HH\\:mm} às {fim:HH\\:mm}, em dias úteis.";
        }, ct);

    /// <summary>Tolerância para etapa perdida e limite de mensagens em 7 dias.</summary>
    public Task<ResultadoDaCobranca> DefinirLimitesAsync(int toleranciaEmDias, int maximoPorSemana, CancellationToken ct = default) =>
        AlterarAsync("Limites da régua alterados", null, regua =>
        {
            regua.DefinirTolerancia(toleranciaEmDias);
            regua.DefinirMaximoPorSemana(maximoPorSemana);
            return $"Limites salvos: até {maximoPorSemana} mensagem(ns) em 7 dias; etapa perdida sai em até {toleranciaEmDias} dia(s).";
        }, ct);

    public Task<ResultadoDaCobranca> AdicionarEtapaAsync(DadosDaEtapa dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var id = Guid.NewGuid();
        return AlterarAsync("Etapa criada", id, regua =>
        {
            var etapa = regua.AdicionarEtapa(id, dados.Nome, dados.Dias, dados.Canal, dados.Modelo());
            return $"Etapa \"{etapa.Nome}\" criada ({etapa.Quando}, {RotulosDaCobranca.Canal(etapa.Canal)}).";
        }, ct);
    }

    public Task<ResultadoDaCobranca> AlterarEtapaAsync(Guid etapaId, DadosDaEtapa dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return AlterarAsync("Etapa alterada", etapaId, regua =>
        {
            var etapa = regua.AlterarEtapa(etapaId, dados.Nome, dados.Dias, dados.Canal, dados.Modelo());
            return $"Etapa \"{etapa.Nome}\" salva. Vale para os próximos envios; o histórico guarda o texto que já saiu.";
        }, ct);
    }

    public Task<ResultadoDaCobranca> LigarEtapaAsync(Guid etapaId, bool ligada, CancellationToken ct = default) =>
        AlterarAsync(ligada ? "Etapa ligada" : "Etapa desligada", etapaId, regua =>
        {
            regua.LigarEtapa(etapaId, ligada);
            return ligada ? "Etapa ligada." : "Etapa desligada.";
        }, ct);

    public async Task<ResultadoDaCobranca> RemoverEtapaAsync(Guid etapaId, CancellationToken ct = default)
    {
        var usada = await repositorio.EtapaJaFoiUsadaAsync(etapaId, ct);
        return await AlterarAsync("Etapa excluída", etapaId, regua =>
        {
            regua.RemoverEtapa(etapaId, usada);
            return "Etapa excluída.";
        }, ct);
    }

    private async Task<ResultadoDaCobranca> AlterarAsync(string acao, Guid? alvo, Func<Regua, string> mudanca, CancellationToken ct)
    {
        if (!usuario.Pode(PermissoesDaCobranca.ConfigurarRegua))
        {
            return ResultadoDaCobranca.SemPermissao("configurar a régua de cobrança");
        }

        var regua = await ExecutorDaRegua.ReguaDaInstalacaoAsync(repositorio, relogio, ct);
        string mensagem;
        try
        {
            mensagem = mudanca(regua);
        }
        catch (RegraDaCobrancaException ex)
        {
            return ResultadoDaCobranca.Falha(ex.Message);
        }

        Trilha.Registrar(repositorio, relogio, usuario, acao, alvo ?? regua.Id, mensagem);
        await repositorio.SalvarAsync(ct);
        return ResultadoDaCobranca.Sucesso(mensagem, alvo ?? regua.Id);
    }

    internal static ReguaVisao Visao(Regua regua, bool emailConfigurado, DadosDaClinicaParaCobranca clinica, bool soEmArquivo = false) => new(
        regua.Id,
        regua.Nome,
        regua.Ligada,
        regua.InicioDoEnvio,
        regua.FimDoEnvio,
        regua.ToleranciaEmDias,
        regua.MaximoPorSemana,
        emailConfigurado,
        Pendencias(emailConfigurado, clinica, soEmArquivo),
        regua.Etapas.Select(e => new EtapaVisao(
            e.Id, e.Nome, e.DiasEmRelacaoAoVencimento, e.Quando, e.Canal, e.Ligada,
            e.Modelo.Assunto, e.Modelo.Texto, e.Modelo.Html, e.Modelo.TextoCurto, e.Modelo.AvisosDeTom())).ToList(),
        ModeloDeMensagem.VariaveisAceitas.Select(v => "{" + v + "}").ToList(),
        soEmArquivo);

    /// <summary>Texto da pendência do modo Arquivo (a ligação da tela o reconhece por este começo).</summary>
    public const string PendenciaSoEmArquivo = "O e-mail está em modo arquivo (homologação): as etapas por e-mail são gravadas em arquivo e nada sai ao paciente. Elas aparecem como \"gravado em arquivo\" e podem ser reenviadas quando o e-mail for ligado de verdade.";

    private static List<string> Pendencias(bool emailConfigurado, DadosDaClinicaParaCobranca clinica, bool soEmArquivo)
    {
        var pendencias = new List<string>();
        var faltas = clinica.FaltasNaIdentificacao();
        if (faltas.Count > 0)
        {
            pendencias.Add($"Falta {string.Join(", ", faltas)} da clínica no cadastro. Sem isso, nenhuma mensagem sai ao paciente: as etapas viram tarefas da equipe.");
        }

        if (string.IsNullOrWhiteSpace(clinica.ChavePix))
        {
            pendencias.Add("A clínica não tem chave PIX cadastrada: as mensagens pedem para o paciente falar com a clínica.");
        }

        if (soEmArquivo)
        {
            pendencias.Add(PendenciaSoEmArquivo);
        }

        if (!emailConfigurado)
        {
            pendencias.Add("O e-mail não está configurado: as etapas por e-mail ficam registradas como \"e-mail não configurado\" e podem ser reenviadas quando ele for ligado.");
        }

        return pendencias;
    }
}

using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.Retencao;

/// <summary>
/// As permissões da retenção (docs/decisoes/retencao.md). A recepção trabalha a lista (convida um paciente por vez, registra
/// contato, dispensa, tira da retenção, registra o aceite); o envio em lote e o cadastro das regras, do preço e do "ligar os
/// convites" são da gerência. O Master tem todas.
/// </summary>
public static class PermissoesDaRetencao
{
    /// <summary>Ver as listas e o resultado, convidar UM paciente, registrar contato, dispensar, tirar da retenção e registrar o aceite.</summary>
    [Permissao("Retenção", "trabalhar a lista", PerfisDePartida = PerfilDePartida.Recepcao | PerfilDePartida.Gerente,
        Descricao = "Ver quem não volta há tempo (pelas regras da clínica), convidar um paciente pelo WhatsApp, registrar o contato por telefone, dispensar com motivo, tirar da retenção quem pediu e registrar o aceite do convite.")]
    public const string Trabalhar = "Recepcao.Retencao";

    /// <summary>Convidar vários pacientes de uma vez (o lote), depois de ver quantos e o custo estimado.</summary>
    [Permissao("Retenção", "convidar em lote", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Convidar pelo WhatsApp, de uma vez, os pacientes de uma regra que podem receber, depois de ver quantos são e o custo estimado da Meta. Nada sai sozinho.")]
    public const string EnviarEmLote = "Recepcao.RetencaoEmLote";

    /// <summary>Cadastrar as regras, o preço por mensagem e ligar os convites (decisão da direção, LGPD).</summary>
    [Permissao("Retenção", "configurar regras e envio", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Cadastrar as regras de retenção (quem não volta há X dias, quem não faz um tipo de atendimento há X dias), o preço da mensagem de marketing e ligar os convites pelo WhatsApp.")]
    public const string Configurar = "Recepcao.ConfigurarRetencao";
}

/// <summary>Uma regra como a tela mostra: o cadastro, o resumo em português e quantos estão na lista agora.</summary>
/// <param name="Resumo">"Sem atendimento há 365 dias · Cardiologia · 40 a 70 anos · só particular".</param>
/// <param name="NaLista">Quantos caíram na regra hoje (para convidar, convidados, querem agendar); zero fora da vigência.</param>
/// <param name="ParaConvidar">Destes, quantos podem ser convidados agora.</param>
public sealed record RegraDeRetencaoNaTela(Guid Id, string Nome, TipoDaRegraDeRetencao Tipo, int Dias, Guid? ProfissionalId, string? Profissional, string? Especialidade,
    Guid? TipoDeAtendimentoId, string? TipoDeAtendimento, int? IdadeMinima, int? IdadeMaxima, PagamentoNaRetencao Pagamento, Guid? ConvenioId, string? Convenio,
    ModeloDaRetencao Modelo, int IntervaloEmDias, int JanelaDoResultadoEmDias, DateOnly VigenteDesde, DateOnly? VigenteAte, bool Ativa, bool Vigente,
    string CriadaPor, DateTimeOffset CriadaEm, string? AlteradaPor, DateTimeOffset? AlteradaEm, string Resumo, int NaLista, int ParaConvidar)
{
    public DadosDaRegraDeRetencao Dados() => new(Nome, Tipo, Dias, ProfissionalId, Especialidade, TipoDeAtendimentoId, IdadeMinima, IdadeMaxima, Pagamento, ConvenioId,
        Modelo, IntervaloEmDias, JanelaDoResultadoEmDias, VigenteDesde, VigenteAte);
}

/// <summary>O último convite ao paciente nesta regra e o que se sabe dele (a situação da mensagem vem do WhatsApp).</summary>
public sealed record ConviteNaTela(Guid ConviteId, DateTimeOffset Em, MeioDoConvite Meio, string Por, SituacaoDaMensagem? Situacao, string? Motivo, RespostaAoConvite Resposta,
    DateTimeOffset? RespondidoEm, string? Resumo);

/// <summary>Um paciente na lista de uma regra.</summary>
/// <param name="Telefone">O telefone do cadastro (a recepção liga).</param>
/// <param name="UltimoCom">O profissional do último atendimento que conta para a regra.</param>
/// <param name="ProfissionalParaAgendar">O profissional que a agenda abre preenchido (o da regra, ou o do último atendimento).</param>
/// <param name="UltimoProfissionalId">O profissional do último atendimento (o de <paramref name="UltimoCom"/>), para o filtro.</param>
/// <param name="UltimaEspecialidade">A especialidade desse profissional, para o filtro.</param>
public sealed record PacienteDaRetencaoNaTela(Guid PacienteId, string Paciente, int? Idade, string? Telefone, DateOnly UltimoAtendimento, int DiasSem, string UltimoCom,
    string? UltimoTipo, string? Convenio, EstadoNaRetencao Estado, DateOnly? PodeConvidarEm, CanalDoConvite Canal, ConviteNaTela? UltimoConvite,
    Guid ProfissionalParaAgendar, bool AceitaConvites, Guid UltimoProfissionalId = default, string? UltimaEspecialidade = null);

/// <summary>Um profissional que aparece na lista da regra (o do último atendimento de alguém): as opções do filtro.</summary>
public sealed record ProfissionalNaRetencao(Guid Id, string Nome, string? Especialidade);

/// <summary>
/// O filtro da lista da retenção (docs/decisoes/filtros.md): o profissional e a especialidade do último atendimento, o estado na
/// regra, o canal do convite (pode receber pelo WhatsApp, sem aceite, sem consentimento, sem celular) e o nome do paciente. Vazio é
/// sem filtro. A lista de uma regra tem dezenas a poucas centenas: filtra em memória DENTRO da consulta, com esta regra.
/// </summary>
public sealed record FiltroDaRetencao
{
    public static FiltroDaRetencao Nenhum { get; } = new();

    public IReadOnlyCollection<Guid> Profissionais { get; init; } = [];

    public string? Especialidade { get; init; }

    public IReadOnlyCollection<EstadoNaRetencao> Estados { get; init; } = [];

    public IReadOnlyCollection<CanalDoConvite> Canais { get; init; } = [];

    public string? Paciente { get; init; }

    /// <summary>Há quanto tempo, a partir do X da regra (<see cref="FaixasSemVoltar"/>). Vazio é sem filtro.</summary>
    public IReadOnlyCollection<FaixaSemVoltar> Faixas { get; init; } = [];

    /// <summary>O X da regra aberta: o serviço preenche antes de filtrar; sem ele, a faixa não filtra.</summary>
    public int? DiasDaRegra { get; init; }

    public bool Ativo => Profissionais.Count > 0 || !string.IsNullOrWhiteSpace(Especialidade) || Estados.Count > 0 || Canais.Count > 0 || Faixas.Count > 0
        || !string.IsNullOrWhiteSpace(Paciente);

    public bool Aceita(PacienteDaRetencaoNaTela p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return Filtros.Escolha.Aceita(Profissionais, p.UltimoProfissionalId)
            && (string.IsNullOrWhiteSpace(Especialidade) || string.Equals(Especialidade.Trim(), p.UltimaEspecialidade?.Trim(), StringComparison.OrdinalIgnoreCase))
            && Filtros.Escolha.Aceita(Estados, p.Estado)
            && Filtros.Escolha.Aceita(Canais, p.Canal)
            && (DiasDaRegra is not { } x || Filtros.Escolha.Aceita(Faixas, FaixasSemVoltar.Da(p.DiasSem, x)))
            && Filtros.TextoDaBusca.Contem(Paciente, p.Paciente);
    }
}

/// <summary>
/// A faixa de "há quanto tempo" do filtro, CONTADA A PARTIR DO X DA REGRA (Chefe e Design, 22/11/2026): quem está na lista já passou
/// do X, então faixa absoluta ("até 6 meses") numa regra de 1 ano nunca traria ninguém. As três: até 1,5 vez o X, de 1,5 a 2 vezes,
/// mais do dobro. Com a regra de 1 ano: "1 ano a 1,5 ano", "1,5 ano a 2 anos", "mais de 2 anos".
/// </summary>
public enum FaixaSemVoltar
{
    AteUmaVezEMeia = 1,
    AteODobro = 2,
    MaisDoDobro = 3,
}

/// <summary>Onde cai cada "há N dias" diante do X da regra, e o rótulo da faixa (uma regra, um lugar).</summary>
public static class FaixasSemVoltar
{
    public static FaixaSemVoltar Da(int diasSem, int diasDaRegra)
    {
        var x = Math.Max(1, diasDaRegra);
        if (diasSem * 2 <= x * 3) return FaixaSemVoltar.AteUmaVezEMeia;
        return diasSem <= x * 2 ? FaixaSemVoltar.AteODobro : FaixaSemVoltar.MaisDoDobro;
    }

    public static string Rotulo(FaixaSemVoltar f, int diasDaRegra)
    {
        var x = Math.Max(1, diasDaRegra);
        return f switch
        {
            FaixaSemVoltar.AteUmaVezEMeia => $"{Duracao(x)} a {Duracao(x * 3 / 2)}",
            FaixaSemVoltar.AteODobro => $"{Duracao(x * 3 / 2)} a {Duracao(x * 2)}",
            _ => $"mais de {Duracao(x * 2)}",
        };
    }

    /// <summary>Dias em palavras curtas: "45 dias", "6 meses", "4,5 meses", "1 ano", "1,5 ano", "2 anos".</summary>
    public static string Duracao(int dias)
    {
        var pt = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        if (dias >= 360)
        {
            var anos = Math.Round(dias / 365m * 2, MidpointRounding.AwayFromZero) / 2;
            return $"{anos.ToString("0.#", pt)} {(anos >= 2 ? "anos" : "ano")}";
        }

        if (dias >= 60)
        {
            var meses = Math.Round(dias / 30m * 2, MidpointRounding.AwayFromZero) / 2;
            return $"{meses.ToString("0.#", pt)} meses";
        }

        return $"{dias} dias";
    }
}

/// <summary>Em que pé está o envio dos convites e por quê.</summary>
/// <param name="Ligado">O convite pelo WhatsApp sai de verdade (ou em arquivo, na homologação) se alguém pedir.</param>
/// <param name="PorQueDesligado">A frase que a tela mostra quando não está ligado (o que falta e quem liga).</param>
public sealed record EnvioDaRetencao(bool Ligado, bool ConvitesLigados, ModoDoEnvioDeWhatsApp Modo, string? PorQueDesligado, decimal? PrecoPorMensagem,
    DateTimeOffset? AlteradaEm, string? AlteradaPor);

/// <summary>A tela da retenção de uma vez: as regras (com quantos em cada), a lista da regra escolhida e quem ficou fora (e por quê).</summary>
/// <param name="Pacientes">A lista da regra que passa no filtro (<see cref="FiltroDaRetencao"/>), na ordem do que pede ação.</param>
/// <param name="NaRegra">Quantos estão na regra sem filtro (o "de 33" da barra de filtros).</param>
/// <param name="ParaConvidarNaRegra">Destes, quantos podem ser convidados agora (o número do topo, sem filtro).</param>
/// <param name="Profissionais">Os profissionais do último atendimento de quem está na regra: as opções do filtro.</param>
public sealed record PainelDaRetencao(IReadOnlyList<RegraDeRetencaoNaTela> Regras, Guid? RegraId, IReadOnlyList<PacienteDaRetencaoNaTela> Pacientes,
    IReadOnlyList<ForaDaLista> Fora, EnvioDaRetencao Envio, int QueremAgendar, int NaRegra = 0, int ParaConvidarNaRegra = 0,
    IReadOnlyList<ProfissionalNaRetencao>? Profissionais = null)
{
    public RegraDeRetencaoNaTela? Regra => Regras.FirstOrDefault(r => r.Id == RegraId);
}

public sealed record ForaDaLista(ForaDaRetencao Motivo, int Quantos);

/// <summary>O resultado de uma regra no período: do convite ao horário marcado.</summary>
/// <param name="Agendaram">Marcaram um horário que combina com a regra até <paramref name="JanelaEmDias"/> dias depois do convite.</param>
/// <param name="Taxa">Agendaram ÷ convidados, em percentual (nulo sem convidado).</param>
public sealed record ResultadoDaRegra(Guid RegraId, string Regra, bool Ativa, int JanelaEmDias, int Convidados, int PeloWhatsApp, int Entregues, int Lidos,
    int Responderam, int QueremAgendar, int SairamDaRetencao, int Agendaram, decimal? Taxa, decimal? CustoEstimado);

public sealed record ResultadoDaRetencao(DateOnly Desde, DateOnly Ate, IReadOnlyList<ResultadoDaRegra> Regras)
{
    public int Convidados => Regras.Sum(r => r.Convidados);

    public int Agendaram => Regras.Sum(r => r.Agendaram);

    public decimal? Taxa => Convidados == 0 ? null : Math.Round(100m * Agendaram / Convidados, 1, MidpointRounding.AwayFromZero);
}

/// <summary>Quem do lote não vai receber pelo WhatsApp, e por quê.</summary>
public sealed record ForaDoLote(CanalDoConvite Canal, int Quantos);

/// <summary>A prévia do lote, antes de enviar: quantos vão, quantos não podem (e por quê), o custo estimado e o texto como o paciente lê.</summary>
/// <param name="Pacientes">Os que vão receber (até o limite do lote), na ordem da lista.</param>
/// <param name="AcimaDoLimite">Os que ficaram para o próximo lote (o lote tem um limite).</param>
public sealed record PreviaDoLote(Guid RegraId, string Regra, int ParaConvidar, IReadOnlyList<Guid> Pacientes, IReadOnlyList<ForaDoLote> NaoRecebem, int AcimaDoLimite,
    decimal? PrecoPorMensagem, decimal? CustoEstimado, string Modelo, string TextoDeExemplo, EnvioDaRetencao Envio)
{
    public int VaoReceber => Pacientes.Count;
}

/// <summary>O que o envio fez, paciente por paciente, somado. Só "enviados" quer dizer que a Meta aceitou.</summary>
/// <param name="NaoSeSabe">Sem resposta da Meta: pode ter saído; NUNCA é reenviado sozinho.</param>
/// <param name="JaConvidados">Já tinham convite desta regra (duplo clique, outra pessoa, o intervalo mínimo): nada saiu.</param>
/// <param name="Pulados">Não podiam receber na hora do envio (sem aceite, sem celular, saíram da lista).</param>
public sealed record LoteDeConvites(int Enviados, int SoEmArquivo, int Recusados, int NaoSeSabe, int JaConvidados, int Pulados, decimal? CustoEstimado)
{
    public int Pedidos => Enviados + SoEmArquivo + Recusados + NaoSeSabe + JaConvidados + Pulados;
}

/// <summary>As escolhas do formulário da regra: o que a clínica já cadastrou (o sistema preenche o que sabe).</summary>
public sealed record OpcoesDaRegra(IReadOnlyList<EscolhaDaRegra> Profissionais, IReadOnlyList<string> Especialidades, IReadOnlyList<EscolhaDaRegra> TiposDeAtendimento, IReadOnlyList<EscolhaDaRegra> Convenios);

public sealed record EscolhaDaRegra(Guid Id, string Nome);

/// <summary>
/// A retenção de pacientes: as regras (cadastro da clínica), quem caiu em cada uma, o convite pelo WhatsApp (um ou em lote, sempre
/// por ação de alguém), o contato registrado, a dispensa, o "não receber mais", o aceite do convite e o resultado. Toda regra mora
/// no motor (<see cref="RegrasDaRetencao"/>); a tela só desenha. Toda escrita grava a trilha no mesmo salvamento.
/// </summary>
public interface IServicoDaRetencao
{
    /// <summary>
    /// Recepcao.Retencao: as regras, a lista da regra escolhida (ou da que mais pede ação), filtrada (<paramref name="filtro"/>;
    /// nulo é nenhum), com a contagem sem filtro, e o estado do envio.
    /// </summary>
    Task<PainelDaRetencao> PainelAsync(Guid? regraId, FiltroDaRetencao? filtro = null, CancellationToken ct = default);

    /// <summary>Recepcao.Retencao: o resultado de cada regra, dos convites feitos desde a data.</summary>
    Task<ResultadoDaRetencao> ResultadoAsync(DateOnly desde, CancellationToken ct = default);

    /// <summary>Recepcao.Retencao (um) ou Recepcao.RetencaoEmLote (vários): a prévia do que sairia.</summary>
    Task<Resultado<PreviaDoLote>> PreviaDoLoteAsync(Guid regraId, IReadOnlyCollection<Guid>? pacientes, CancellationToken ct = default);

    /// <summary>
    /// Convida pelo WhatsApp. Um paciente pede Recepcao.Retencao; mais de um, Recepcao.RetencaoEmLote. Cada paciente é conferido de
    /// novo na hora (na regra, para convidar, pode receber); a chave única segura o duplo clique; nenhum envio é repetido sozinho.
    /// </summary>
    Task<Resultado<LoteDeConvites>> ConvidarAsync(Guid regraId, IReadOnlyCollection<Guid> pacientes, CancellationToken ct = default);

    Task<Resultado> RegistrarContatoAsync(Guid regraId, Guid pacienteId, MeioDoConvite meio, RespostaAoConvite resposta, string? resumo, CancellationToken ct = default);

    Task<Resultado> DispensarAsync(Guid regraId, Guid pacienteId, string? motivo, DateOnly? ate, CancellationToken ct = default);

    Task<Resultado> NaoReceberMaisAsync(Guid pacienteId, MotivoDeNaoReceber motivo, string? observacao, CancellationToken ct = default);

    Task<Resultado> RegistrarAceiteAsync(Guid pacienteId, bool aceita, string? origem, CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarRetencao: as escolhas do formulário da regra.</summary>
    Task<OpcoesDaRegra> OpcoesDaRegraAsync(CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarRetencao: cria (sem id) ou altera a regra.</summary>
    Task<Resultado<Guid>> SalvarRegraAsync(Guid? regraId, DadosDaRegraDeRetencao dados, CancellationToken ct = default);

    Task<Resultado> DesativarRegraAsync(Guid regraId, CancellationToken ct = default);

    Task<Resultado> ReativarRegraAsync(Guid regraId, CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarRetencao: liga ou desliga os convites e guarda o preço da mensagem de marketing.</summary>
    Task<Resultado> SalvarEnvioAsync(bool convitesLigados, decimal? precoPorMensagem, CancellationToken ct = default);
}

namespace CDML.Aplicacao.Implantacao;

/// <summary>
/// O que o sistema sabe da configuração da clínica, lido das telas de Cadastros que já existem. Cada fato nulo quer dizer
/// "não consegui ler" (falha ou falta de permissão), que nunca se confunde com "não há nada".
/// </summary>
/// <param name="CamposDaClinicaQueFaltam">Os campos dos documentos impressos e dos recibos ainda em branco (razão social, CNPJ…).</param>
/// <param name="ProfissionaisAtivos">Profissionais ativos no cadastro.</param>
/// <param name="ProfissionaisSemConselhoOuEspecialidade">Ativos sem número no conselho ou sem especialidade.</param>
/// <param name="SalasAtivas">Salas (consultórios) ativas, para a chamada e o painel.</param>
/// <param name="ProfissionaisSemGrade">Profissionais da agenda ainda sem grade de horários.</param>
/// <param name="PrecosVigentes">Preços vigentes na tabela do particular.</param>
/// <param name="TemContaDeCaixa">Existe ao menos uma conta do tipo caixa, ativa.</param>
/// <param name="FormasDoBalcaoQueFaltam">As contas do balcão ainda não definidas (PIX, cartões).</param>
/// <param name="OutrosUsuariosAtivos">Pessoas ativas com acesso além do Master (a equipe).</param>
/// <param name="PlanoDeContasVazio">B43: o plano de contas ainda não tem categoria (banco novo). Nulo: não consegui ler.</param>
/// <param name="ContaDoBalcaoPorPadrao">A conta do PIX e dos cartões que o padrão do primeiro uso escolheu e ninguém conferiu ainda (o nome); nula quando conferida.</param>
/// <param name="OQueUsaRespondido">v88: o Master já disse o que a clínica usa (Convênio, Pacotes, WhatsApp…). Nulo: não lido (só o Master lê).</param>
/// <param name="AdministraAcessos">Quem olha administra os acessos (o Master): só ele cria usuário; para os outros o passo é "feito pelo Master".</param>
public sealed record FatosDaClinica(
    IReadOnlyList<string>? CamposDaClinicaQueFaltam,
    int? ProfissionaisAtivos,
    int? ProfissionaisSemConselhoOuEspecialidade,
    int? SalasAtivas,
    int? ProfissionaisSemGrade,
    int? PrecosVigentes,
    bool? TemContaDeCaixa,
    IReadOnlyList<string>? FormasDoBalcaoQueFaltam,
    int? OutrosUsuariosAtivos,
    bool AdministraAcessos = true,
    bool? PlanoDeContasVazio = false,
    bool? PixConfigurado = null,
    bool? NfseConfigurada = null,
    string? ContaDoBalcaoPorPadrao = null,
    bool? OQueUsaRespondido = null);

public enum SituacaoDoPasso
{
    Pronto,
    Falta,
    NaoLido,
}

/// <summary>Um passo do roteiro: o que é, se está pronto, a frase do que falta e a tela de Cadastros que resolve.</summary>
/// <param name="Endereco">A tela que já existe para este passo (uma porta por pergunta): o roteiro não tem formulário próprio.</param>
public sealed record PassoDaConfiguracao(string Id, string Rotulo, SituacaoDoPasso Situacao, string Frase, string Endereco)
{
    public bool Pronto => Situacao == SituacaoDoPasso.Pronto;
}

/// <summary>O roteiro inteiro: os passos na ordem e se a clínica já pode abrir.</summary>
/// <param name="PlanoDeContasVazio">B43: o passo do pagamento pede primeiro o plano de contas inicial (a tela oferece carregá-lo ali).</param>
public sealed record RoteiroAvaliado(IReadOnlyList<PassoDaConfiguracao> Passos, bool PlanoDeContasVazio = false)
{
    public int Prontos => Passos.Count(p => p.Pronto);

    /// <summary>Todos os passos prontos: o primeiro atendimento pode acontecer.</summary>
    public bool ProntoParaAbrir => Passos.All(p => p.Pronto);

    /// <summary>O primeiro passo que falta (por onde continuar), ou nulo com tudo pronto.</summary>
    public PassoDaConfiguracao? Proximo => Passos.FirstOrDefault(p => !p.Pronto);
}

/// <summary>
/// A primeira configuração da clínica: os passos antes do primeiro atendimento (os sete de base, mais a chave PIX e a NFS-e quando lidas) e quando cada um está pronto. A regra
/// mora aqui, num lugar só: a tela do roteiro (Cadastros › Primeira configuração) e o cartão "pronto para abrir" do Início
/// leem a mesma avaliação. O estado vem sempre do que está gravado: parar e voltar não perde nada.
/// </summary>
public static class RoteiroDaPrimeiraConfiguracao
{
    public const string OQueUsa = "o-que-usa";
    public const string DadosDaClinica = "clinica";
    public const string Profissionais = "profissionais";
    public const string Salas = "salas";
    public const string Agenda = "agenda";
    public const string Particular = "particular";
    public const string Pagamento = "pagamento";
    public const string Usuarios = "usuarios";
    public const string Pix = "pix";
    public const string Nfse = "nfse";

    private const string NaoLido = "Não consegui ler este cadastro agora. Abra a tela para conferir.";

    public static RoteiroAvaliado Avaliar(FatosDaClinica f)
    {
        ArgumentNullException.ThrowIfNull(f);
        return new RoteiroAvaliado(
        [
            // v88 (dono, 28/11/2026: menu de ~55 para ~30 itens): o 1º passo, só para quem lê os recursos (o Master).
            .. (f.OQueUsaRespondido is { } respondido ? [OQueAClinicaUsa(respondido)] : Array.Empty<PassoDaConfiguracao>()),
            Clinica(f.CamposDaClinicaQueFaltam),
            ProfissionaisDaClinica(f.ProfissionaisAtivos, f.ProfissionaisSemConselhoOuEspecialidade),
            SalasEPainel(f.SalasAtivas),
            GradeDaAgenda(f.ProfissionaisAtivos, f.ProfissionaisSemGrade),
            TabelaDoParticular(f.PrecosVigentes),
            FormasDePagamento(f.TemContaDeCaixa, f.FormasDoBalcaoQueFaltam, f.PlanoDeContasVazio, f.ContaDoBalcaoPorPadrao),
            UsuariosEPerfis(f.OutrosUsuariosAtivos, f.AdministraAcessos),
            // D052: os mesmos pendentes do Início e de Notas fiscais (uma fonte só). Sem leitura (nulo), o passo não entra.
            .. (f.PixConfigurado is { } pix ? [ChavePix(pix)] : Array.Empty<PassoDaConfiguracao>()),
            .. (f.NfseConfigurada is { } nfse ? [NotaFiscal(nfse)] : Array.Empty<PassoDaConfiguracao>()),
        ], f.PlanoDeContasVazio == true);
    }

    /// <summary>"O que a clínica usa?": liga e desliga os Recursos de uma vez; o que não usa sai do menu e do Ctrl K.</summary>
    private static PassoDaConfiguracao OQueAClinicaUsa(bool respondido) => new(OQueUsa, "O que a clínica usa?",
        respondido ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        respondido ? "O que a clínica não usa saiu do menu. Dá para mudar em Recursos." : "Diga o que a clínica usa: o resto sai do menu.",
        "configuracao/recursos?passo=o-que-usa");

    private static PassoDaConfiguracao Clinica(IReadOnlyList<string>? faltam) => new(DadosDaClinica, "Dados da clínica",
        faltam is null ? SituacaoDoPasso.NaoLido : faltam.Count == 0 ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        faltam is null ? NaoLido : faltam.Count == 0 ? "Recibos e documentos já saem com o nome, o CNPJ e o endereço." : $"Falta {Lista(faltam)}.",
        "configuracao/integracoes?aba=clinica");

    private static PassoDaConfiguracao ProfissionaisDaClinica(int? ativos, int? incompletos) => new(Profissionais, "Profissionais",
        ativos is null || incompletos is null ? SituacaoDoPasso.NaoLido
            : ativos > 0 && incompletos == 0 ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        ativos is null || incompletos is null ? NaoLido
            : ativos == 0 ? "Nenhum profissional cadastrado."
            : incompletos > 0 ? $"{Quantos(incompletos.Value, "profissional", "profissionais")} sem conselho ou especialidade."
            : $"{Quantos(ativos.Value, "profissional ativo", "profissionais ativos")}, com conselho e especialidade.",
        "configuracao/profissionais");

    private static PassoDaConfiguracao SalasEPainel(int? salas) => new(Salas, "Salas e painel",
        salas is null ? SituacaoDoPasso.NaoLido : salas > 0 ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        salas is null ? NaoLido : salas > 0 ? $"{Quantos(salas.Value, "sala ativa", "salas ativas")} para chamar no painel." : "Nenhuma sala para chamar o paciente.",
        "recepcao/salas");

    private static PassoDaConfiguracao GradeDaAgenda(int? ativos, int? semGrade) => new(Agenda, "Grade da agenda",
        ativos is null || semGrade is null ? SituacaoDoPasso.NaoLido
            : ativos > 0 && semGrade == 0 ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        ativos is null || semGrade is null ? NaoLido
            : ativos == 0 ? "A grade vem depois do primeiro profissional."
            : semGrade > 0 ? $"{Quantos(semGrade.Value, "profissional", "profissionais")} sem grade de horários."
            : "Todos os profissionais têm grade de horários.",
        "recepcao/agenda?acao=grade");

    private static PassoDaConfiguracao TabelaDoParticular(int? precos) => new(Particular, "Tabela do particular",
        precos is null ? SituacaoDoPasso.NaoLido : precos > 0 ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        precos is null ? NaoLido : precos > 0 ? $"{Quantos(precos.Value, "preço vigente", "preços vigentes")}." : "Nenhum preço do particular cadastrado.",
        "configuracao/particular");

    /// <summary>
    /// Pagamento (dono, 26/11/2026: nada trava a recepção; caixa simples: sem abrir nem fechar caixa). O que tem padrão seguro nasce
    /// sozinho no primeiro uso e não é "falta": a conta "Caixa da recepção", o plano de contas inicial, as formas e a categoria da receita (1.01). Fica para a
    /// decisão humana só a conta de verdade do PIX e dos cartões: enquanto não definida, ou enquanto for a do padrão sem conferir.
    /// </summary>
    private static PassoDaConfiguracao FormasDePagamento(bool? caixa, IReadOnlyList<string>? faltam, bool? planoVazio, string? porPadrao)
    {
        const string Porta = "configuracao/particular?aba=contas";
        if (caixa is null || faltam is null)
            return new(Pagamento, "Pagamento", SituacaoDoPasso.NaoLido, NaoLido, Porta);
        var sozinhos = new List<string>();
        // Caixa simples (dono, 26/11/2026): não há caixa para abrir; a conta "Caixa da recepção" nasce no primeiro recebimento, sem dizer.
        if (planoVazio == true) sozinhos.Add("o plano de contas inicial nasce no primeiro recebimento");
        var nota = sozinhos.Count == 0 ? string.Empty : $" Sem travar a recepção: {Lista(sozinhos)}.";
        var contasQueFaltam = faltam.Where(x => x != "a categoria da receita").ToList();
        if (porPadrao is not null)
            return new(Pagamento, "Pagamento", SituacaoDoPasso.Falta,
                $"Confira: o PIX e os cartões caem em \"{porPadrao}\", escolhida sozinha no primeiro uso. Troque pela conta de verdade, se for outra.{nota}", Porta);
        if (contasQueFaltam.Count > 0)
            return new(Pagamento, "Pagamento", SituacaoDoPasso.Falta,
                $"Defina {Lista(contasQueFaltam)}. Enquanto isso, o primeiro recebimento usa o banco cadastrado (ou cria \"Recebimentos no banco\").{nota}", Porta);
        return new(Pagamento, "Pagamento", SituacaoDoPasso.Pronto, $"Dinheiro, PIX e cartões já têm conta de destino.{nota}", Porta);
    }

    /// <summary>
    /// Pronto quando há ao menos uma pessoa ativa além do Master (UX, 19/11: o passo prendia o cartão do Gerente, que não cria
    /// usuário). Para quem não administra acessos, a frase diz que é feito pelo Master; o botão já some (sem permissão de abrir).
    /// </summary>
    private static PassoDaConfiguracao UsuariosEPerfis(int? outros, bool administra) => new(Usuarios, "Usuários e perfis",
        outros is null ? SituacaoDoPasso.NaoLido : outros > 0 ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        outros is null ? "Só quem administra os acessos (o Master) confere este passo."
            : outros > 0 ? (administra ? "" : "Feito pelo Master: ") + $"{Quantos(outros.Value, "pessoa da equipe", "pessoas da equipe")} com acesso."
            : administra ? "Só você entra no sistema. Convide a equipe." : "Feito pelo Master: falta convidar a equipe.",
        "acessos");

    private static PassoDaConfiguracao ChavePix(bool configurada) => new(Pix, "Chave PIX",
        configurada ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        configurada ? "O recibo sai com o PIX copia e cola." : "Falta a chave PIX: o recibo sai sem PIX copia e cola.",
        "configuracao/integracoes?aba=pix");

    private static PassoDaConfiguracao NotaFiscal(bool configurada) => new(Nfse, "Nota fiscal (NFS-e)",
        configurada ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta,
        configurada ? "Item da lista de serviços, ISS e descrição configurados." : "Falta configurar a NFS-e: item da lista de serviços, alíquota do ISS e descrição.",
        "notas-fiscais");

    private static string Quantos(int n, string um, string varios) => n == 1 ? $"1 {um}" : $"{n} {varios}";

    /// <summary>"a", "a e b", "a, b e c".</summary>
    internal static string Lista(IReadOnlyList<string> itens) => itens.Count switch
    {
        0 => string.Empty,
        1 => itens[0],
        _ => $"{string.Join(", ", itens.Take(itens.Count - 1))} e {itens[^1]}",
    };
}

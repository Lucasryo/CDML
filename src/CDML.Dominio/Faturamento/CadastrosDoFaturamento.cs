using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Faturamento;

/// <summary>
/// A carteirinha de um paciente num convênio, com validade. A nova guia vem preenchida por aqui
/// (regra de UX 3); carteirinha trocada se desativa e a nova se cadastra, sem apagar a antiga.
/// </summary>
public sealed class CarteirinhaDoPaciente
{
    private CarteirinhaDoPaciente()
    {
        Numero = string.Empty;
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>A contraparte do tipo Paciente.</summary>
    public Guid PacienteId { get; private set; }
    /// <summary>
    /// Só pela mescla de cadastros duplicados de paciente (a MESMA pessoa cadastrada duas vezes, decisão em
    /// docs/decisoes/recepcao.md): o registro passa para o cadastro que fica. Nada mais muda — valor, situação e trilha ficam.
    /// </summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;


    public Guid ConvenioId { get; private set; }

    /// <summary>"Juntar convênios" (v95): o que era do convênio que sai passa ao que fica. Verdadeiro se mudou.</summary>
    public bool JuntarConvenio(Guid sai, Guid fica)
    {
        if (ConvenioId != sai) return false;
        ConvenioId = fica;
        return true;
    }

    /// <summary>numeroCarteira no TISS (até 20).</summary>
    public string Numero { get; private set; }

    public DateOnly? Validade { get; private set; }

    public bool Ativa { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public string CriadaPorNome { get; private set; }

    public static CarteirinhaDoPaciente Criar(Guid pacienteId, Guid convenioId, string numero, DateOnly? validade, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var c = new CarteirinhaDoPaciente { Id = Guid.NewGuid(), PacienteId = pacienteId, ConvenioId = convenioId, Ativa = true, CriadaEm = agora, CriadaPorNome = autor.Nome };
        c.Alterar(numero, validade);
        return c;
    }

    public void Alterar(string numero, DateOnly? validade)
    {
        var n = (numero ?? string.Empty).Trim();
        if (n.Length == 0)
        {
            throw new RegraVioladaException("Informe o número da carteirinha.", "numero");
        }

        if (n.Length > 20)
        {
            throw new RegraVioladaException("O número da carteirinha tem até 20 caracteres (TISS).", "numero");
        }

        Numero = n;
        Validade = validade;
    }

    public void Desativar() => Ativa = false;

    public void Ativar() => Ativa = true;
}

/// <summary>
/// Profissional da clínica com o que a guia pede: conselho, número, UF, CBO e especialidade. Pode estar
/// ligado à contraparte do tipo Profissional (para o repasse); a guia copia os dados no atendimento.
/// </summary>
public sealed class ProfissionalDaClinica
{
    private ProfissionalDaClinica()
    {
        Nome = string.Empty;
        Conselho = string.Empty;
        NumeroNoConselho = string.Empty;
        UfDoConselho = string.Empty;
        Cbo = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    /// <summary>Sigla do conselho (CRM, CRP, CREFITO…); conferida na tabela 26 do TISS.</summary>
    public string Conselho { get; private set; }

    public string NumeroNoConselho { get; private set; }

    /// <summary>Sigla da UF do conselho; conferida na tabela 59.</summary>
    public string UfDoConselho { get; private set; }

    /// <summary>CBO de 6 números (tabela 24).</summary>
    public string Cbo { get; private set; }

    public string? Especialidade { get; private set; }

    /// <summary>A especialidade foi renomeada no cadastro da clínica: passa a guardar o nome novo (no mesmo salvamento da renomeação).</summary>
    public void RenomearEspecialidade(string novoNome) => Especialidade = novoNome;

    /// <summary>v90: desmarcado em "Quem atende" da especialidade, o cadastro deixa de tê-la (as duas pontas ficam coerentes).</summary>
    public void TirarEspecialidade() => Especialidade = null;

    public Guid? ContraparteId { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    /// <summary>
    /// F4 (teste de uso do Master, 01/12/2026): o profissional foi cadastrado SEM acesso de propósito ("não usa o sistema"), e o selo
    /// deixa de cobrar acesso. Falso nos cadastros que já existiam (ninguém escolheu); dar acesso depois desfaz.
    /// </summary>
    public bool SemAcessoDeProposito { get; private set; }

    public void DefinirSemAcessoDeProposito(bool semAcesso) => SemAcessoDeProposito = semAcesso;

    /// <summary>v111: este cadastro foi juntado em outro (o que ficou). Fica desativado, como histórico; nada dele se apaga.</summary>
    public Guid? JuntadoEmId { get; private set; }

    /// <summary>v111: os cadastros parecidos que o Master disse serem de OUTRA pessoa (os Ids, separados por ";"): o aviso não volta.</summary>
    public string? DiferentesDe { get; private set; }

    /// <summary>Só pela junção de profissionais: desativa e marca em quem ficou.</summary>
    public void MarcarJuntado(Guid ficaId)
    {
        if (ficaId == Id)
        {
            throw new RegraVioladaException("Escolha dois cadastros diferentes.", "profissional");
        }

        JuntadoEmId = ficaId;
        Ativo = false;
    }

    public bool EDiferenteDe(Guid outroId) => (DiferentesDe ?? string.Empty).Contains(outroId.ToString("N"), StringComparison.Ordinal);

    /// <summary>"É outra pessoa": o parecido deixa de ser avisado. Guarda os 40 mais recentes.</summary>
    public void MarcarDiferenteDe(Guid outroId)
    {
        if (outroId == Id || EDiferenteDe(outroId))
        {
            return;
        }

        var lista = (DiferentesDe ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries).Append(outroId.ToString("N")).ToList();
        DiferentesDe = string.Join(';', lista.Skip(Math.Max(0, lista.Count - 40)));
    }

    /// <summary>Só pela junção: o cadastro que fica e veio incompleto de outro sistema ganha o registro do que sai.</summary>
    public void CompletarCom(ProfissionalDaClinica outro)
    {
        ArgumentNullException.ThrowIfNull(outro);
        if (Incompleto && !outro.Incompleto)
        {
            Conselho = outro.Conselho;
            NumeroNoConselho = outro.NumeroNoConselho;
            UfDoConselho = outro.UfDoConselho;
            Cbo = outro.Cbo;
        }

        Especialidade ??= outro.Especialidade;
        ContraparteId ??= outro.ContraparteId;
        if (AssinaturaArquivo is null && outro.AssinaturaArquivo is { } chave && outro.AssinaturaTipo is { } tipo)
        {
            AssinaturaArquivo = chave;
            AssinaturaTipo = tipo;
            AssinaturaEm = outro.AssinaturaEm;
            outro.RemoverAssinatura();
        }
    }

    public static ProfissionalDaClinica Criar(string nome, string conselho, string numero, string uf, string cbo, string? especialidade, Guid? contraparteId, DateTimeOffset agora)
    {
        var p = new ProfissionalDaClinica { Id = Guid.NewGuid(), Ativo = true, CriadoEm = agora };
        p.Alterar(nome, conselho, numero, uf, cbo, especialidade, contraparteId);
        return p;
    }

    /// <summary>O marcador do que o sistema de origem não trouxe (conselho, número, UF ou CBO): o dono completa em Cadastros.</summary>
    public const string AInformar = "A INFORMAR";

    /// <summary>
    /// O profissional que veio de outro sistema SEM conselho ou sem número (importação, dono e Chefe, 23/11/2026): entra DESATIVADO,
    /// com "A INFORMAR" no que faltou, para o histórico dele não se perder. Não marca agenda nem vai em guia enquanto não for
    /// completado (Alterar confere tudo de novo) e ativado. O número leva a referência de lá ("A INF 1234567"), para não repetir.
    /// </summary>
    public static ProfissionalDaClinica ImportarIncompleto(string nome, string? conselho, string? uf, string? cbo, string? especialidade, string referencia,
        DateTimeOffset agora)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0)
        {
            throw new RegraVioladaException("Informe o nome do profissional.", "nome");
        }

        var c = (conselho ?? string.Empty).Trim().ToUpperInvariant();
        var u = (uf ?? string.Empty).Trim().ToUpperInvariant();
        var cb = (cbo ?? string.Empty).Trim();
        var r = (referencia ?? string.Empty).Trim();
        return new ProfissionalDaClinica
        {
            Id = Guid.NewGuid(), Ativo = false, CriadoEm = agora, Nome = n.Length > 70 ? n[..70] : n,
            Conselho = TabelasTiss.Conselhos.ContainsKey(c) ? c : AInformar,
            NumeroNoConselho = ("A INF " + r) is var num && num.Length > 15 ? num[..15] : "A INF " + r,
            UfDoConselho = TabelasTiss.Ufs.ContainsKey(u) ? u : "--",
            Cbo = cb.Length == 6 && cb.All(char.IsAsciiDigit) ? cb : "000000",
            Especialidade = string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim(),
        };
    }

    /// <summary>Verdadeiro quando o cadastro veio incompleto de outro sistema e ainda falta o conselho, o número, a UF ou o CBO.</summary>
    public bool Incompleto => Conselho == AInformar || NumeroNoConselho.StartsWith("A INF ", StringComparison.Ordinal) || UfDoConselho == "--" || Cbo == "000000";

    public void Alterar(string nome, string conselho, string numero, string uf, string cbo, string? especialidade, Guid? contraparteId)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0 || n.Length > 70)
        {
            throw new RegraVioladaException("Informe o nome do profissional (até 70 caracteres, como vai na guia).", "nome");
        }

        var c = (conselho ?? string.Empty).Trim().ToUpperInvariant();
        if (!TabelasTiss.Conselhos.ContainsKey(c))
        {
            throw new RegraVioladaException("Conselho fora da tabela do TISS: use a sigla (CRM, CRP, CREFITO, COREN…).", "conselho");
        }

        var num = (numero ?? string.Empty).Trim();
        if (num.Length == 0 || num.Length > 15)
        {
            throw new RegraVioladaException("Informe o número no conselho (até 15 caracteres).", "numeroNoConselho");
        }

        var u = (uf ?? string.Empty).Trim().ToUpperInvariant();
        if (!TabelasTiss.Ufs.ContainsKey(u))
        {
            throw new RegraVioladaException("UF do conselho inválida: use a sigla do estado (SP, RJ…).", "uf");
        }

        var cb = (cbo ?? string.Empty).Trim();
        if (cb.Length != 6 || !cb.All(char.IsAsciiDigit))
        {
            throw new RegraVioladaException("O CBO tem 6 números.", "cbo");
        }

        Nome = n;
        Conselho = c;
        NumeroNoConselho = num;
        UfDoConselho = u;
        Cbo = cb;
        Especialidade = string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim();
        ContraparteId = contraparteId;
    }

    /// <summary>Liga o cadastro para pagamento do repasse sem mexer no resto nem revalidar o que veio de antes.</summary>
    public void LigarCadastroDePagamento(Guid contraparteId) => ContraparteId = contraparteId;

    public ProfissionalDaGuia ParaGuia() => new(Nome, Conselho, NumeroNoConselho, UfDoConselho, Cbo, ContraparteId);

    /// <summary>
    /// v107 (dono, 03/12/2026): a assinatura digitalizada do profissional, a imagem que sai na folha impressa acima da linha. A chave
    /// do arquivo no armazenamento (fora da pasta da versão; nunca um caminho) e o tipo (image/png ou image/jpeg). Nulo: sem imagem.
    /// </summary>
    public string? AssinaturaArquivo { get; private set; }

    public string? AssinaturaTipo { get; private set; }

    public DateTimeOffset? AssinaturaEm { get; private set; }

    public void TrocarAssinatura(string chave, string tipo, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chave);
        ArgumentException.ThrowIfNullOrWhiteSpace(tipo);
        AssinaturaArquivo = chave;
        AssinaturaTipo = tipo;
        AssinaturaEm = agora;
    }

    /// <summary>A imagem sai da folha; o arquivo fica guardado (o armazenamento nunca apaga) e a trilha diz quem removeu.</summary>
    public void RemoverAssinatura()
    {
        AssinaturaArquivo = null;
        AssinaturaTipo = null;
        AssinaturaEm = null;
    }

    public void Desativar() => Ativo = false;

    /// <summary>O cadastro juntado em outro (v111) não volta: reativá-lo recriaria o duplicado.</summary>
    public void Ativar() => Ativo = JuntadoEmId is null ? true
        : throw new RegraVioladaException("Este cadastro foi juntado em outro e não volta a ficar ativo: use o cadastro que ficou.", "profissional");
}

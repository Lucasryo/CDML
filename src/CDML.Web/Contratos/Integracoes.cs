namespace CDML.Web.Contratos;

/// <summary>Como o servidor está enviando e-mail. Muda na configuração do servidor (Email__Modo), não nesta tela.</summary>
public enum ModoDoEmail
{
    /// <summary>Nada é enviado; as etapas por e-mail ficam em espera.</summary>
    Desligado,
    /// <summary>Mensagens gravadas em arquivo para conferência, sem envio.</summary>
    Arquivo,
    /// <summary>Envio real pelo Resend.</summary>
    Resend
}

public enum SituacaoDoRequisito
{
    Pronto,
    Falta,
    /// <summary>A tela não tem como saber (ex.: domínio verificado no provedor); quem configura confere.</summary>
    NaoVerificado
}

/// <summary>Um item de "Para ligar o envio real".</summary>
public sealed record RequisitoDoEmail(string Texto, string Detalhe, SituacaoDoRequisito Situacao);

/// <summary>O e-mail de envio (régua, recibo, pacote). Não configurado diz o que falta, nunca "falhou".</summary>
public sealed record EstadoDoEmail(ModoDoEmail Modo, bool Configurado, string? Remetente, IReadOnlyList<RequisitoDoEmail> ParaLigar);

public sealed record ChavePixDaClinica(string? Chave, string? NomeDoRecebedor, string? Cidade);

public enum TipoDeFeriado
{
    Nacional,
    Estadual,
    Municipal
}

/// <summary>Um feriado na lista. Nacional vem da lista oficial e não se remove (Id nulo); estadual e municipal são cadastro da clínica.</summary>
public sealed record FeriadoNaTela(Guid? Id, DateOnly Data, string Nome, TipoDeFeriado Tipo);

/// <summary>
/// Dados da clínica usados no menu, nos recibos e nas mensagens. Sem razão social, CNPJ e endereço, nenhuma mensagem de
/// cobrança sai ao paciente (CDC art. 42-A). O logotipo, até chegar o arquivo original, é o monograma.
/// </summary>
public sealed record DadosDaClinica(string? RazaoSocial, string? NomeDeExibicao, string? Cnpj, string? Endereco, string? Telefone);

public sealed record ConfiguracoesDeIntegracao(EstadoDoEmail Email, ChavePixDaClinica Pix, IReadOnlyList<FeriadoNaTela> Feriados, DadosDaClinica Clinica);

public interface IIntegracoesDaClinica
{
    Task<ConfiguracoesDeIntegracao> LerAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarPixAsync(ChavePixDaClinica pix, CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarClinicaAsync(DadosDaClinica clinica, CancellationToken ct = default);
    /// <summary>Feriado estadual ou municipal da clínica (nacional não se cadastra).</summary>
    Task<ResultadoDaAcao> AdicionarFeriadoAsync(DateOnly? data, string? nome, TipoDeFeriado? tipo, CancellationToken ct = default);
    Task<ResultadoDaAcao> RemoverFeriadoAsync(Guid id, CancellationToken ct = default);
}

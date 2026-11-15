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

/// <summary>O que aconteceu com o e-mail de teste. Cada um tem a sua cara na tela (sucesso, erro, atenção, informação).</summary>
public enum DesfechoDoTesteDeEmail
{
    /// <summary>O provedor aceitou (no modo Arquivo: gravado em arquivo). Aceito ainda não é entregue.</summary>
    Aceito,
    /// <summary>O provedor respondeu e recusou: a frase diz o motivo.</summary>
    Recusado,
    /// <summary>Sem resposta certa (rede, tempo esgotado, erro do provedor): pode ter saído.</summary>
    NaoConfirmado,
    /// <summary>O e-mail não está ligado neste servidor: nada foi tentado.</summary>
    NaoLigado
}

/// <summary>O último e-mail de teste, como ficou na trilha. O endereço vem mascarado (g***@dominio).</summary>
public sealed record UltimoTesteDeEmailNaTela(DateTimeOffset Em, string Por, string Para, DesfechoDoTesteDeEmail Desfecho, string Frase);

/// <summary>
/// O e-mail de envio (régua, recibo, pacote). Não configurado diz o que falta, nunca "falhou". Configurado diz só que há o
/// necessário para tentar; quem prova que o envio funciona é o e-mail de teste.
/// </summary>
/// <param name="Pendencias">O que falta configurar no servidor, uma frase por item, dizendo o que fazer.</param>
/// <param name="Rotulo">O selo, que diz a verdade em cada modo: "Desligado", "Só em arquivo (nada sai)", "Falta configurar" ou "Ligado".</param>
/// <param name="TomDoRotulo">Tipo do Selo: "" (neutro), "atencao" ou "sucesso". Vem da ligação, nunca de regra na tela.</param>
/// <param name="FraseDoRemetente">De onde os e-mails saem, ou, no modo Arquivo, que nada sai. Nula sem remetente.</param>
public sealed record EstadoDoEmail(ModoDoEmail Modo, bool Configurado, string? Remetente, IReadOnlyList<string> Pendencias, UltimoTesteDeEmailNaTela? UltimoTeste,
    string Rotulo, string TomDoRotulo, string? FraseDoRemetente);

/// <summary>
/// Resposta do e-mail de teste. <see cref="Ok"/> falso: nada foi tentado (endereço inválido, sem permissão) e <see cref="Erros"/>
/// diz o campo ("Para"). Ok verdadeiro: o teste foi feito e <see cref="Desfecho"/> diz o que o provedor respondeu, com a
/// frase em <see cref="Mensagem"/>; <see cref="Email"/> é o estado já com este teste como o último.
/// </summary>
public sealed record ResultadoDoTesteDeEmail(bool Ok, DesfechoDoTesteDeEmail? Desfecho, string Mensagem, IReadOnlyDictionary<string, string> Erros, EstadoDoEmail? Email)
{
    public string? Erro(string campo) => Erros.TryGetValue(campo, out var e) ? e : null;
}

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
/// cobrança sai ao paciente (CDC art. 42-A). O logotipo, até chegar o arquivo original, é o monograma. O CNES vai no lote TISS:
/// sem ele, nenhum lote de guias é gerado.
/// </summary>
public sealed record DadosDaClinica(string? RazaoSocial, string? NomeDeExibicao, string? Cnpj, string? Endereco, string? Telefone, string? Cnes = null);

public sealed record ConfiguracoesDeIntegracao(EstadoDoEmail Email, ChavePixDaClinica Pix, IReadOnlyList<FeriadoNaTela> Feriados, DadosDaClinica Clinica);

public interface IIntegracoesDaClinica
{
    Task<ConfiguracoesDeIntegracao> LerAsync(CancellationToken ct = default);
    /// <summary>Manda um e-mail de teste (sem cobrança) para o endereço digitado, pelo modo configurado. Só com Integracoes.Configurar.</summary>
    Task<ResultadoDoTesteDeEmail> EnviarEmailDeTesteAsync(string? para, CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarPixAsync(ChavePixDaClinica pix, CancellationToken ct = default);
    Task<ResultadoDaAcao> SalvarClinicaAsync(DadosDaClinica clinica, CancellationToken ct = default);
    /// <summary>Feriado estadual ou municipal da clínica (nacional não se cadastra).</summary>
    Task<ResultadoDaAcao> AdicionarFeriadoAsync(DateOnly? data, string? nome, TipoDeFeriado? tipo, CancellationToken ct = default);
    Task<ResultadoDaAcao> RemoverFeriadoAsync(Guid id, CancellationToken ct = default);
}

namespace CDML.Dominio.Cobranca;

/// <summary>
/// Uma parcela em aberto, como o núcleo financeiro a entrega à régua. A régua não lê as tabelas do
/// financeiro: recebe esta foto pela porta <c>ILeituraDeTitulosParaCobranca</c>.
/// </summary>
/// <param name="ParcelaId">Identificador da parcela no financeiro. É a chave da idempotência da régua.</param>
/// <param name="TituloId">O título (conta a receber) a que a parcela pertence.</param>
/// <param name="Origem">Particular recebe mensagem; convênio vira aviso interno.</param>
/// <param name="DevedorId">Quem paga: o responsável financeiro, que pode não ser o paciente. Para convênio, o convênio.</param>
/// <param name="NomeDoDevedor">Nome completo de quem paga. A mensagem usa só o primeiro nome.</param>
/// <param name="Email">E-mail do próprio devedor. Nunca de terceiro.</param>
/// <param name="Telefone">Celular do próprio devedor, com DDD, em qualquer formatação.</param>
/// <param name="AutorizaEmail">O devedor autorizou receber comunicação de cobrança por e-mail (LGPD).</param>
/// <param name="AutorizaWhatsApp">O devedor autorizou receber comunicação de cobrança por WhatsApp (LGPD).</param>
/// <param name="PediuParaNaoReceber">O cadastro diz que o devedor pediu para não receber mensagens.</param>
/// <param name="SaldoEmAberto">Quanto falta pagar desta parcela, com duas casas.</param>
/// <param name="Vencimento">Data de vencimento combinada.</param>
/// <param name="Situacao">Situação atual no financeiro.</param>
/// <param name="Descricao">Uso interno da equipe (ex.: "Pacote fisioterapia 3/10"). Nunca vai na mensagem: pode revelar dado de saúde.</param>
public sealed record ParcelaParaCobranca(
    Guid ParcelaId,
    Guid TituloId,
    OrigemDoTitulo Origem,
    Guid DevedorId,
    string NomeDoDevedor,
    string? Email,
    string? Telefone,
    bool AutorizaEmail,
    bool AutorizaWhatsApp,
    bool PediuParaNaoReceber,
    decimal SaldoEmAberto,
    DateOnly Vencimento,
    SituacaoDaParcela Situacao,
    string Descricao);

/// <summary>A situação atual de uma parcela, para parar a régua quando ela é paga e para medir a eficácia.</summary>
/// <param name="QuitadaEm">Dia em que o saldo chegou a zero, quando paga.</param>
/// <param name="ValorRecebido">Quanto já entrou nesta parcela.</param>
public sealed record SituacaoAtualDaParcela(
    Guid ParcelaId,
    SituacaoDaParcela Situacao,
    decimal SaldoEmAberto,
    DateOnly? QuitadaEm,
    decimal ValorRecebido);

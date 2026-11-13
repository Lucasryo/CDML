namespace CDML.Aplicacao.Portas;

// Lote de guias no padrão TISS (troca prestador → operadora, só arquivo). Os DTOs são desta porta, independentes das
// entidades do faturamento: a aplicação traduz a guia dela para cá. Códigos de terminologia (conselho, UF, CBO, tabela,
// tipo de atendimento…) vão como o texto do código TISS ("06", "33", "225125", "22"…); o XSD confere cada um.

/// <summary>Como o prestador (a clínica) é identificado na operadora. Cada operadora pede um dos três.</summary>
public enum TipoDeIdentificacaoTiss
{
    CodigoNaOperadora,
    Cnpj,
    Cpf
}

/// <param name="Valor">Só dígitos (CNPJ alfanumérico em maiúsculas), ou o código que a operadora deu ao prestador.</param>
public sealed record IdentificacaoTiss(TipoDeIdentificacaoTiss Tipo, string Valor);

/// <summary>O prestador que envia o lote e executa as guias.</summary>
/// <param name="Nome">Nome do contratado (vai como solicitante na SP/SADT, quando o solicitante é a própria clínica).</param>
/// <param name="Cnes">Código CNES da clínica (até 7 caracteres; "9999999" quando a operadora aceita sem CNES).</param>
public sealed record PrestadorTiss(IdentificacaoTiss Identificacao, string Nome, string Cnes);

/// <param name="RegistroAns">Registro da operadora na ANS, 6 dígitos.</param>
public sealed record OperadoraTiss(string RegistroAns, string? Nome = null);

/// <param name="AtendimentoRecemNascido">Atendimento do recém-nascido com a carteira da mãe.</param>
public sealed record BeneficiarioTiss(string NumeroCarteira, bool AtendimentoRecemNascido = false);

/// <param name="Conselho">Código do conselho (tabela de domínio TISS: "06" = CRM…).</param>
/// <param name="Uf">Código IBGE da UF do conselho ("33" = RJ…).</param>
/// <param name="Cbos">CBO da especialidade (tabela TISS).</param>
public sealed record ProfissionalTiss(string? Nome, string Conselho, string NumeroNoConselho, string Uf, string Cbos);

/// <param name="CodigoTabela">Tabela do procedimento ("22" = TUSS procedimentos, "18", "19", "20", "90", "98", "00").</param>
public sealed record ProcedimentoTiss(string CodigoTabela, string Codigo, string Descricao);

/// <summary>Guia de consulta (uma consulta, um procedimento).</summary>
/// <param name="IndicacaoAcidente">"0" trabalho, "1" trânsito, "2" outros, "9" não acidente.</param>
/// <param name="RegimeAtendimento">"01" ambulatorial… (tabela TISS).</param>
/// <param name="TipoConsulta">"1" primeira, "2" seguimento, "3" pré-natal, "4" por encaminhamento.</param>
public sealed record GuiaConsultaTiss(
    string NumeroGuiaPrestador,
    BeneficiarioTiss Beneficiario,
    ProfissionalTiss Executante,
    DateOnly DataAtendimento,
    ProcedimentoTiss Procedimento,
    decimal Valor,
    string TipoConsulta = "1",
    string IndicacaoAcidente = "9",
    string RegimeAtendimento = "01",
    string? NumeroGuiaOperadora = null,
    string? Observacao = null);

/// <summary>Autorização da SP/SADT (quando a operadora autorizou antes).</summary>
public sealed record AutorizacaoTiss(DateOnly Data, string? NumeroGuiaOperadora = null, string? Senha = null, DateOnly? ValidadeDaSenha = null);

/// <summary>Um procedimento executado na SP/SADT.</summary>
/// <param name="ReducaoAcrescimo">Fator de redução ou acréscimo (1,00 = sem).</param>
/// <param name="ValorTotal">Como a aplicação calculou (quantidade × unitário × fator, com a regra de arredondamento dela).</param>
public sealed record ItemSpSadtTiss(int Sequencial, DateOnly Data, ProcedimentoTiss Procedimento, int Quantidade, decimal ValorUnitario, decimal ValorTotal, decimal ReducaoAcrescimo = 1.00m);

/// <summary>Guia de SP/SADT (exames, terapias, procedimentos ambulatoriais).</summary>
/// <param name="Solicitante">Quem pediu; nulo = a própria clínica (prestador do lote).</param>
/// <param name="CaraterAtendimento">"1" eletivo, "2" urgência/emergência.</param>
/// <param name="TipoAtendimento">Tabela TISS ("04" consulta, "05"… ver a do Guia TISS).</param>
public sealed record GuiaSpSadtTiss(
    string NumeroGuiaPrestador,
    BeneficiarioTiss Beneficiario,
    ProfissionalTiss ProfissionalSolicitante,
    IReadOnlyList<ItemSpSadtTiss> Procedimentos,
    string TipoAtendimento,
    string CaraterAtendimento = "1",
    string IndicacaoAcidente = "9",
    string RegimeAtendimento = "01",
    AutorizacaoTiss? Autorizacao = null,
    PrestadorTiss? Solicitante = null,
    DateOnly? DataSolicitacao = null,
    string? IndicacaoClinica = null,
    string? GuiaPrincipal = null,
    string? Observacao = null);

/// <summary>
/// Um lote para a operadora. O padrão aceita UM tipo de guia por lote (e no máximo 100 guias): por isso há um lote
/// por tipo, <see cref="LoteDeConsultasTiss"/> ou <see cref="LoteDeSpSadtTiss"/>, e a aplicação separa as guias por tipo.
/// </summary>
/// <param name="SequencialTransacao">Sequencial da transação do prestador (até 12 caracteres), único por envio.</param>
/// <param name="GeradoEm">Data e hora do registro da transação (vão no horário de Brasília).</param>
public abstract record LoteParaTiss(string NumeroLote, string SequencialTransacao, DateTimeOffset GeradoEm, PrestadorTiss Prestador, OperadoraTiss Operadora);

/// <summary>Lote só de guias de consulta.</summary>
public sealed record LoteDeConsultasTiss(string NumeroLote, string SequencialTransacao, DateTimeOffset GeradoEm, PrestadorTiss Prestador, OperadoraTiss Operadora,
    IReadOnlyList<GuiaConsultaTiss> Guias) : LoteParaTiss(NumeroLote, SequencialTransacao, GeradoEm, Prestador, Operadora);

/// <summary>Lote só de guias de SP/SADT.</summary>
public sealed record LoteDeSpSadtTiss(string NumeroLote, string SequencialTransacao, DateTimeOffset GeradoEm, PrestadorTiss Prestador, OperadoraTiss Operadora,
    IReadOnlyList<GuiaSpSadtTiss> Guias) : LoteParaTiss(NumeroLote, SequencialTransacao, GeradoEm, Prestador, Operadora);

/// <summary>Uma falha do arquivo TISS, linha a linha, com a frase em português e o texto técnico do validador.</summary>
/// <param name="Linha">Linha no XML (0 quando a falha é do lote inteiro, antes de gerar).</param>
/// <param name="Campo">Nome da tag TISS envolvida, quando se sabe.</param>
/// <param name="Detalhe">Mensagem original do validador (inglês), para quem dá suporte.</param>
public sealed record FalhaTiss(int Linha, int Coluna, string? Campo, string Frase, string? Detalhe = null);

/// <summary>O lote gerado: o XML (texto e bytes em ISO-8859-1, como o padrão pede), o hash e as falhas.</summary>
/// <param name="Arquivo">Os bytes para gravar e enviar. Não reformate: o hash é do conteúdo exato.</param>
/// <param name="Falhas">Vazia quando o arquivo passou no XSD. Com falha, o arquivo NÃO deve ser enviado.</param>
public sealed record LoteTissGerado(string Versao, string NomeDoArquivo, string Xml, byte[] Arquivo, string Hash, IReadOnlyList<FalhaTiss> Falhas)
{
    public bool Valido => Falhas.Count == 0;
}

/// <summary>
/// Gera o XML do lote de guias no padrão TISS e confere contra os XSD oficiais. A versão é parâmetro: a que cada convênio
/// aceita é cadastro do convênio. Versão fora de <see cref="VersoesSuportadas"/> volta como falha, sem arquivo.
/// </summary>
public interface IGeradorDeLoteTiss
{
    /// <summary>As versões do padrão que este gerador sabe escrever e validar (hoje, "4.03.00").</summary>
    IReadOnlyList<string> VersoesSuportadas { get; }

    LoteTissGerado Gerar(LoteParaTiss lote, string versao);

    /// <summary>Confere um XML TISS qualquer (enviado ou recebido) contra os XSD da versão e confere o hash. Vazia = válido.</summary>
    IReadOnlyList<FalhaTiss> Validar(Stream xml, string versao);
}

using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// O pedido de um exame feito em parceria, via convênio ("exames em parceria são exames realizados via convênio e geram guia",
/// decisão do dono, 16/11/2026): a recepção escolhe o paciente, o exame e o convênio parceiro (um dos ligados ao exame), e o
/// pedido nasce JUNTO com o rascunho da guia SP/SADT para aquele convênio, no mesmo salvamento. Não ocupa a grade da clínica.
/// A situação é a da guia (o faturamento a leva adiante); o pedido guarda o que a recepção fez, quem e quando. Nada se apaga: o
/// pedido errado se corrige cancelando a guia no faturamento.
/// </summary>
public sealed class PedidoDeExameEmParceria
{
    private PedidoDeExameEmParceria()
    {
        Exame = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid TipoDeAtendimentoId { get; private set; }

    /// <summary>O nome do exame no dia do pedido (o cadastro pode ser renomeado depois; o pedido guarda o que foi pedido).</summary>
    public string Exame { get; private set; }

    /// <summary>O convênio parceiro que faz o exame e recebe a guia.</summary>
    public Guid ConvenioId { get; private set; }

    /// <summary>O dia do exame (vai na guia como a data do atendimento).</summary>
    public DateOnly DataDoExame { get; private set; }

    /// <summary>O rascunho da guia que nasceu com o pedido.</summary>
    public Guid GuiaId { get; private set; }

    /// <summary>O protocolo do resultado em "Documentos para entregar", quando a recepção pediu para acompanhar.</summary>
    public Guid? DocumentoId { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    /// <summary>Quem chama já conferiu (<see cref="RegrasDaParceria.ConferirPedido"/>) e criou o rascunho da guia no mesmo salvamento.</summary>
    public static PedidoDeExameEmParceria Registrar(Guid pacienteId, TipoDeAtendimentoDaAgenda exame, Guid convenioId, DateOnly dataDoExame, Guid guiaId,
        Guid? documentoId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(exame);
        ArgumentNullException.ThrowIfNull(autor);
        if (pacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o paciente.", "paciente");
        }

        if (guiaId == Guid.Empty)
        {
            throw new RegraVioladaException("O pedido em parceria nasce com a guia: nada foi gravado.", "guia");
        }

        return new PedidoDeExameEmParceria
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, TipoDeAtendimentoId = exame.Id, Exame = exame.Nome, ConvenioId = convenioId, DataDoExame = dataDoExame,
            GuiaId = guiaId, DocumentoId = documentoId, CriadoEm = agora, CriadoPorNome = autor.Nome,
        };
    }
}

/// <summary>
/// As regras do exame em parceria, num lugar só (sem banco, com teste): o que recusa o pedido e diz o que fazer, e as frases de
/// quando alguém tenta marcar o exame em parceria na grade.
/// </summary>
public static class RegrasDaParceria
{
    /// <summary>Até quantos dias para trás a data do exame aceita (o exame já feito, registrado depois).</summary>
    public const int DiasParaTras = 30;

    /// <summary>Até quantos dias à frente a data do exame aceita.</summary>
    public const int DiasAFrente = 180;

    /// <summary>
    /// A recusa de marcar (ou pôr na espera) um exame em parceria na grade: não ocupa a agenda de ninguém da clínica. A frase diz
    /// onde ele se pede.
    /// </summary>
    public static string FraseDaGrade(string exame) =>
        $"{exame} é feito em parceria, via convênio: não ocupa a agenda da clínica. Registre o pedido em Pré-atendimento › Exames em parceria (gera a guia para o convênio).";

    /// <summary>
    /// Confere o pedido antes de qualquer gravação: o exame existe, está ativo e é em parceria; o convênio escolhido está entre
    /// os ligados a ele; o exame tem o código TUSS (vai na guia); a data cabe na janela. Recusa com a frase e o campo.
    /// </summary>
    public static void ConferirPedido(TipoDeAtendimentoDaAgenda? exame, Guid? convenioId, DateOnly? dataDoExame, DateOnly hoje)
    {
        if (exame is null || !exame.Ativo)
        {
            throw new RegraVioladaException("Exame não encontrado ou desativado: escolha outro.", "exame");
        }

        if (!exame.EmParceria)
        {
            throw new RegraVioladaException($"{exame.Nome} é feito na clínica: marque na agenda.", "exame");
        }

        if (exame.ConveniosParceiros.Length == 0)
        {
            throw new RegraVioladaException($"{exame.Nome} ainda não tem convênio parceiro: a gerência liga em Cadastros › Especialidades e exames.", "convenio");
        }

        if (convenioId is not { } convenio || convenio == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o convênio parceiro que faz o exame.", "convenio");
        }

        if (!exame.FeitoPor(convenio))
        {
            throw new RegraVioladaException($"Este convênio não faz {exame.Nome} em parceria: escolha um dos ligados ao exame.", "convenio");
        }

        if (exame.CodigoDoProcedimento is null)
        {
            throw new RegraVioladaException($"{exame.Nome} está sem o código TUSS, que vai na guia: a gerência preenche em Cadastros › Especialidades e exames.", "exame");
        }

        if (dataDoExame is not { } data)
        {
            throw new RegraVioladaException("Informe o dia do exame (vai na guia).", "data");
        }

        if (data < hoje.AddDays(-DiasParaTras) || data > hoje.AddDays(DiasAFrente))
        {
            throw new RegraVioladaException($"O dia do exame vai de {DiasParaTras} dias atrás a {DiasAFrente} dias à frente.", "data");
        }
    }

    /// <summary>
    /// A senha que a recepção já tem (o paciente trouxe o pedido autorizado) vai na guia; sem senha, a guia entra na fila de
    /// Autorizações do faturamento quando o convênio exige. Senha com validade antes do exame recusa.
    /// </summary>
    public static void ConferirSenha(string? senha, DateOnly? validade, DateOnly dataDoExame)
    {
        var s = string.IsNullOrWhiteSpace(senha) ? null : senha.Trim();
        if (s is null)
        {
            if (validade is not null)
            {
                throw new RegraVioladaException("Informe a senha da autorização, ou deixe a validade em branco.", "senha");
            }

            return;
        }

        if (s.Length > AutorizacaoDoAgendamento.SenhaMaxima)
        {
            throw new RegraVioladaException($"A senha tem até {AutorizacaoDoAgendamento.SenhaMaxima} caracteres (TISS).", "senha");
        }

        if (validade is { } v && v < dataDoExame)
        {
            throw new RegraVioladaException("A senha vence antes do dia do exame: peça outra ao convênio, ou deixe em branco para o faturamento resolver.", "validadeDaSenha");
        }
    }
}

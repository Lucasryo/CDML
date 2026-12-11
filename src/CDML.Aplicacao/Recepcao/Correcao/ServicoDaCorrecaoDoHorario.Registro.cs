using System.Linq.Expressions;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Crm;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>v118 (A1): o que acompanha o horário corrigido, e o que fica onde está (com o porquê).</summary>
public sealed partial class ServicoDaCorrecaoDoHorario
{
    /// <summary>
    /// O que passa para o paciente (ou o profissional) certo, pelo nome da entidade. O teste <c>CorrigirProfissionalOuPacienteTests</c>
    /// confere, por reflexão, que toda entidade do domínio presa ao horário ou ao atendimento e com paciente ou profissional está aqui
    /// ou em <see cref="NaoAcompanham"/>: tabela nova não fica para trás.
    /// </summary>
    public static IReadOnlyList<string> Acompanham { get; } =
    [
        nameof(AtendimentoClinico), nameof(Prescricao), nameof(Atestado), nameof(PedidoDeExame), nameof(DocumentoClinico), nameof(DocumentoImportado),
        nameof(AnexoDoPaciente), nameof(DeclaracaoEmitida), nameof(AchadoPorRegiao), nameof(AdendoAoExamePorRegiao), nameof(ResultadoDeExame),
        nameof(GlicemiaNoAtendimento), nameof(DocumentoNaCentralDeDocumentos), nameof(TriagemDoAtendimento), nameof(RetornoDevido),
    ];

    /// <summary>O que fica onde está, com o porquê (o teste de reflexão lê esta lista).</summary>
    public static IReadOnlyDictionary<string, string> NaoAcompanham { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(ExameDicom)] = "O exame de imagem tem PDF e portal próprios: move-se na ficha (Mover), e a correção do paciente recusa até lá.",
        [nameof(RegistroRetiradoDoProntuario)] = "Lacrado onde foi retirado (A7): é a prova do que estava escrito no paciente errado.",
        ["RecebimentoNoBalcao"] = "Dinheiro: é do Financeiro, pelo contrato IContaNaCorrecaoDoAtendimento.",
        [nameof(AvisoDoPaciente)] = "Aviso já mostrado a quem recebeu: é histórico de quem leu.",
        [nameof(PreConsulta)] = "Respondida no portal por quem entrou com a senha dele: fica com quem respondeu.",
        [nameof(AvaliacaoDaConsulta)] = "Feita por quem avaliou, no portal: fica com quem avaliou.",
        [nameof(PedidoDeAgendamento)] = "O pedido do portal é de quem pediu: histórico.",
        [nameof(EnvioDeWhatsAppDoCrm)] = "Mensagem já enviada a quem recebeu: histórico.",
        ["MensagemDeWhatsApp"] = "Mensagem já enviada a quem recebeu: histórico.",
        ["MensagemRecebidaDoWhatsApp"] = "Mensagem que a pessoa mandou: fica com quem mandou.",
        ["PacienteAfetado"] = "O aviso do imprevisto foi dado a quem recebeu: histórico.",
        ["OrcamentoDoParticular"] = "O orçamento foi entregue a quem pediu: histórico.",
        [nameof(PedidoDeEspera)] = "O pedido da lista de espera é de quem pediu: histórico.",
    };

    /// <summary>
    /// Revisão da Qualidade (v118): o que não guarda o paciente, só o horário ou o atendimento, e por isso vai junto sem cópia nenhuma.
    /// Cada um diz por que isso está certo, ou qual recusa o protege (o teste de reflexão lê esta lista também).
    /// </summary>
    public static IReadOnlyDictionary<string, string> SeguemOHorario { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ConsumoDePacote"] = "A sessão baixada é do pacote do paciente de antes: a parte do Financeiro (ContaNaCorrecaoDoAtendimento) recusa trocar o paciente até usarem \"Não usar o pacote\".",
        ["ProcedimentoNoAtendimento"] = "O procedimento é do atendimento e vai com ele; a conta do extra (ChaveDoExtra) passa ao paciente certo pela parte do Financeiro.",
        ["DevolucaoNoBalcao"] = "Dinheiro: com devolução feita no atendimento, a parte do Financeiro recusa a correção e diz o caminho (desfazer, corrigir, devolver de novo).",
        ["LiberacaoDoPagamento"] = "É do horário e do caixa: libera pagar depois, sem nome de paciente; vai junto com o horário.",
        ["ItemDaProducaoNoFechamento"] = "Repasse: nasce da conta do horário; trocado o médico, a parte do Financeiro acerta o repasse (RepasseDaCorrecao).",
        ["MovimentoDeEstoque"] = "Material gasto no horário: é do estoque da clínica, não do paciente.",
        ["AutorizacaoDoAgendamento"] = "A senha do convênio é do paciente de antes: trocar o paciente é recusado com autorização pedida (FraseDaAutorizacao).",
        ["TeleconsultaDoAgendamento"] = "O aceite da teleconsulta é de quem aceitou: trocar o paciente é recusado depois do aceite (FraseDaTeleconsulta).",
        ["ContatoDoAgendamento"] = "O contato de confirmação fica na história do horário; a correção volta a confirmação para agendado.",
        ["ChamadaDoPaciente"] = "A chamada no painel já aconteceu: histórico do horário.",
        ["InteracaoDoCrm"] = "Contato do CRM já feito com quem recebeu: histórico.",
        ["ExecucaoNaSala"] = "Registro clínico da sala, preso ao horário: vai junto com ele.",
        ["AdendoDaEvolucao"] = "Preso à evolução: vai junto com o atendimento.",
        ["FichaPreenchida"] = "Presa ao atendimento: vai junto com ele.",
    };

    /// <summary>
    /// Lê (e, ao gravar, passa) o registro do horário. Devolve as frases de "acompanham" e de "já emitidos" (papel que saiu com o nome de
    /// antes). A trilha leva só o tipo e a data de cada documento, nunca o texto clínico.
    /// </summary>
    private async Task<(List<string> Acompanham, List<string> Emitidos)> RegistroAsync(Agendamento a, AtendimentoClinico? at, Guid pacPara, Guid profPara,
        bool gravar, CancellationToken ct)
    {
        var acompanham = new List<string>();
        var emitidos = new List<string>();
        var paciente = pacPara != a.PacienteId;
        var profissional = profPara != a.ProfissionalId;

        Task<List<T>> ListaAsync<T>(Expression<Func<T, bool>> onde) where T : class =>
            Dados.ListarAsync((gravar ? Dados.Consultar<T>() : Dados.Ler<T>()).Where(onde), ct);

        void Contar(int n, string um, string varios)
        {
            if (n > 0) acompanham.Add(n == 1 ? um : $"{n} {varios}");
        }

        // Presos ao horário (com ou sem atendimento no consultório).
        var triagens = await ListaAsync<TriagemDoAtendimento>(x => x.AgendamentoId == a.Id).ConfigureAwait(false);
        var retornos = await ListaAsync<RetornoDevido>(x => x.AgendamentoDeOrigemId == a.Id).ConfigureAwait(false);
        if (profissional)
        {
            Contar(triagens.Count, "a triagem", "triagens");
            Contar(retornos.Count, "o retorno devido", "retornos devidos");
            if (gravar)
            {
                triagens.ForEach(x => x.TransferirProfissional(profPara));
                retornos.ForEach(x => x.TransferirProfissional(a.ProfissionalId, profPara));
            }
        }

        if (!paciente)
        {
            return (acompanham, emitidos);
        }

        if (!profissional)
        {
            Contar(triagens.Count, "a triagem", "triagens");
            Contar(retornos.Count, "o retorno devido", "retornos devidos");
        }

        var declaracoes = await ListaAsync<DeclaracaoEmitida>(x => x.AgendamentoId == a.Id).ConfigureAwait(false);
        var atId = at?.Id;
        var anexos = await ListaAsync<AnexoDoPaciente>(x => (x.AgendamentoId == a.Id || (atId != null && x.AtendimentoId == atId)) && x.ApagadoEm == null)
            .ConfigureAwait(false);
        emitidos.AddRange(declaracoes.Select(d => $"Declaração de comparecimento de {Dia(d.EmitidaEm)}"));
        Contar(declaracoes.Count, "a declaração de comparecimento", "declarações de comparecimento");
        Contar(anexos.Count, "1 anexo", "anexos");
        if (gravar)
        {
            triagens.ForEach(x => x.TransferirPaciente(pacPara));
            retornos.ForEach(x => x.TransferirPaciente(pacPara));
            declaracoes.ForEach(x => x.TransferirPaciente(pacPara));
            anexos.ForEach(x => x.TransferirPaciente(pacPara));
        }

        if (at is null)
        {
            return (acompanham, emitidos);
        }

        // Presos ao atendimento do consultório.
        var receitas = await ListaAsync<Prescricao>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var atestados = await ListaAsync<Atestado>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var pedidos = await ListaAsync<PedidoDeExame>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var documentos = await ListaAsync<DocumentoClinico>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var importados = await ListaAsync<DocumentoImportado>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var achados = await ListaAsync<AchadoPorRegiao>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var adendosDoExame = await ListaAsync<AdendoAoExamePorRegiao>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var resultados = await ListaAsync<ResultadoDeExame>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var glicemias = await ListaAsync<GlicemiaNoAtendimento>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);
        var naCentral = await ListaAsync<DocumentoNaCentralDeDocumentos>(x => x.AtendimentoId == at.Id).ConfigureAwait(false);

        acompanham.Insert(0, at.Finalizado ? "a evolução" : "o atendimento aberto no consultório");
        if (at.Finalizado && at.FinalizadoEm is { } fim) emitidos.Insert(0, $"Evolução finalizada de {Dia(fim)}{(at.FinalizadoPorNome is { } por ? $" ({por})" : null)}");
        emitidos.AddRange(receitas.Select(x => $"Receita de {Dia(x.EmitidaEm)} ({x.ProfissionalNome})"));
        emitidos.AddRange(atestados.Select(x => $"Atestado de {Dia(x.EmitidoEm)} ({x.ProfissionalNome})"));
        emitidos.AddRange(pedidos.Select(x => $"Pedido de exame de {Dia(x.PedidoEm)} ({x.ProfissionalNome})"));
        emitidos.AddRange(documentos.Select(x => $"{x.Titulo} de {Dia(x.EmitidoEm)} ({x.ProfissionalNome})"));
        Contar(receitas.Count + atestados.Count + pedidos.Count + documentos.Count, "1 documento", "documentos");
        Contar(importados.Count, "1 documento importado", "documentos importados");
        Contar(achados.Count + adendosDoExame.Count + resultados.Count + glicemias.Count + naCentral.Count, "1 outro registro do atendimento", "outros registros do atendimento");
        if (gravar)
        {
            at.TransferirPaciente(pacPara);
            receitas.ForEach(x => x.TransferirPaciente(pacPara));
            atestados.ForEach(x => x.TransferirPaciente(pacPara));
            pedidos.ForEach(x => x.TransferirPaciente(pacPara));
            documentos.ForEach(x => x.TransferirPaciente(pacPara));
            importados.ForEach(x => x.TransferirPaciente(pacPara));
            achados.ForEach(x => x.TransferirPaciente(pacPara));
            adendosDoExame.ForEach(x => x.TransferirPaciente(pacPara));
            resultados.ForEach(x => x.TransferirPaciente(pacPara));
            glicemias.ForEach(x => x.TransferirPaciente(pacPara));
            naCentral.ForEach(x => x.TransferirPaciente(pacPara));
        }

        return (acompanham, emitidos);
    }

    private string Dia(DateTimeOffset em) => em.ToOffset(Agora.Offset).ToString("dd/MM/yyyy", PtBr);
}

using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>O que saiu da tentativa: a guia criada (rascunho) ou, sem ela, o motivo que ficou no atendimento.</summary>
internal sealed record TentativaDaGuia(Guia? Guia, string? Motivo);

/// <summary>
/// A guia do atendimento de convênio, num lugar só (v107, defeito da produção de 03/12/2026): o "atendido" da recepção, o "finalizar"
/// do consultório e a conclusão automática criam o rascunho da guia no MESMO salvamento do atendido. Antes, só a recepção criava; o
/// médico que finalizava deixava a guia "pendente" com uma frase vaga e ninguém sabia o que faltava. A regra do faturamento que recusa
/// o rascunho (falta o código, convênio pausado…) vira "guia pendente" com a frase dela; o faturamento completa em Convênios › Sem guia.
/// </summary>
internal static class GuiaAoConcluir
{
    /// <summary>
    /// Tenta o rascunho da guia do atendimento de convênio já atendido, SEM salvar. Particular, ou guia já criada: não faz nada.
    /// </summary>
    public static async Task<TentativaDaGuia> TentarSemSalvarAsync(IDadosDoFinanceiro dados, Agendamento a, Autor autor, DateTimeOffset agora, string origem,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        if (a.ConvenioId is null || a.Situacao != SituacaoDoAgendamento.Atendido || a.Guia == GuiaDoAtendimento.Enviada) return new(null, null);
        try
        {
            var dadosDaGuia = await DadosAsync(dados, a, ct).ConfigureAwait(false);
            var guia = await ServicoDeGuias.AdicionarRascunhoAsync(dados, dadosDaGuia, autor, agora, $"{origem}, do atendimento de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}", ct)
                .ConfigureAwait(false);
            a.RegistrarGuia(guia.Id);
            return new(guia, null);
        }
        catch (RegraVioladaException e)
        {
            // A regra do faturamento recusou o rascunho: nada da guia foi acrescentado; o atendimento fica atendido, pendente, com o motivo.
            a.MarcarGuiaPendente(e.Message);
            return new(null, a.MotivoDaGuiaPendente);
        }
    }

    /// <summary>
    /// O código do procedimento que vai na guia: o do agendamento; senão o do tipo de atendimento (Serviços e preços), para o horário
    /// marcado ou importado antes de o tipo ter código; senão, na consulta e no retorno, o da agenda do profissional. Nunca um palpite.
    /// </summary>
    internal static async Task<string?> CodigoAsync(IDadosDoFinanceiro dados, Agendamento a, CancellationToken ct)
    {
        if (a.CodigoDoProcedimento is { Length: > 0 } doHorario) return doHorario;
        if (a.TipoDeAtendimentoId is { } tipoId)
        {
            var doTipo = await dados.PrimeiroAsync(dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipoId).Select(t => t.CodigoDoProcedimento), ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(doTipo)) return doTipo;
        }

        if (!Agendamento.EhConsulta(a.Tipo)) return null;
        var daAgenda = await dados.PrimeiroAsync(dados.Ler<AgendaDoProfissional>().Where(x => x.Id == a.ProfissionalId).Select(x => x.ProcedimentoDaConsulta), ct).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(daAgenda) ? null : daAgenda;
    }

    /// <summary>A frase de quando falta o código: diz o que falta e onde completar (regra de UX 5).</summary>
    internal static string FaltaOCodigo(Agendamento a, string profissional) => Agendamento.EhConsulta(a.Tipo)
        ? $"A consulta de {profissional} não tem o código do procedimento: informe o código em Convênios › Sem guia e crie a guia (ou ponha o código no tipo de atendimento, em Serviços e preços)."
        : $"Falta o código do procedimento d{(a.Tipo == TipoDeAgendamento.Sessao ? "a sessão" : "o exame")}: informe o código em Convênios › Sem guia e crie a guia (ou ponha o código no tipo de atendimento, em Serviços e preços).";

    /// <summary>
    /// O que o sistema sabe para o rascunho (regra de UX 3): paciente, convênio, carteirinha do dia, profissional (como vai na guia), data,
    /// tipo, o código (<see cref="CodigoAsync"/>) e a autorização prévia registrada.
    /// </summary>
    private static async Task<DadosDaGuia> DadosAsync(IDadosDoFinanceiro dados, Agendamento a, CancellationToken ct)
    {
        var convenioId = a.ConvenioId!.Value;
        var profissional = await dados.PrimeiroAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == a.ProfissionalId), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException("O profissional do atendimento não foi encontrado no cadastro.", "profissional");
        var codigo = await CodigoAsync(dados, a, ct).ConfigureAwait(false) ?? throw new RegraVioladaException(FaltaOCodigo(a, profissional.Nome), "procedimento");

        var nome = await dados.PrimeiroAsync(dados.Ler<Contraparte>().Where(c => c.Id == a.PacienteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? string.Empty;
        var carteirinhas = await dados.ListarAsync(dados.Ler<CarteirinhaDoPaciente>().Where(c => c.PacienteId == a.PacienteId)
            .Select(c => new CarteirinhaParaAviso(c.ConvenioId, c.Numero, c.Validade, c.Ativa)), ct).ConfigureAwait(false);
        var carteirinha = RegrasDaAgenda.CarteirinhaDoDia(convenioId, carteirinhas, a.Data);
        var consulta = Agendamento.EhConsulta(a.Tipo);

        // A autorização prévia que a recepção registrou vai na guia (um dado, um lugar): só a autorizada, do mesmo convênio, válida no dia.
        var registro = await dados.PrimeiroAsync(dados.Ler<AutorizacaoDoAgendamento>().Where(r => r.AgendamentoId == a.Id), ct).ConfigureAwait(false);
        var autorizacao = RegrasDaAutorizacaoPrevia.ParaAGuia(registro, a.ConvenioId, a.Data);
        return new DadosDaGuia(
            consulta ? TipoDeGuia.Consulta : TipoDeGuia.SpSadt,
            convenioId,
            a.PacienteId,
            nome,
            carteirinha?.Numero,
            carteirinha?.Validade,
            a.Data,
            profissional.ParaGuia(),
            autorizacao?.Senha,
            autorizacao?.ValidadeDaSenha,
            [(codigo, null, 1)],
            null,
            consulta ? (a.Tipo == TipoDeAgendamento.Retorno ? TipoDeConsulta.Retorno : TipoDeConsulta.Primeira) : null,
            consulta ? null : TipoDeAtendimento.Exame,
            autorizacao?.DataDaAutorizacao);
    }
}

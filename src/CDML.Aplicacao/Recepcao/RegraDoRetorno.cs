using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v95 (dono, 29/11/2026: "Retira isso de retorno grátis também!"): o retorno grátis automático SAIU por inteiro. O retorno é um tipo de
/// atendimento comum, com o preço dele na tabela (pode ser R$ 0,00). Aqui fica só a especialidade do atendimento, que o preço do
/// catálogo (<see cref="ContaDoAgendamento.PrecoPeloCatalogoAsync"/>, do Financeiro) ainda lê por baixo, sem aparecer em tela.
/// </summary>
public static class RegraDoRetorno
{
    /// <summary>
    /// A especialidade do atendimento, pelo catálogo: a do serviço escolhido (o tipo de atendimento, "Consulta de Cardiologia") e, sem
    /// ela, a do profissional. É a mesma que o preço usa (<see cref="ContaDoAgendamento.PrecoDoAgendamentoAsync"/>).
    /// </summary>
    public static async Task<string?> EspecialidadeDoAtendimentoAsync(IDadosDoFinanceiro dados, Guid profissionalId, Guid? tipoDeAtendimentoId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (tipoDeAtendimentoId is { } tipo
            && await dados.PrimeiroAsync(dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipo).Select(t => t.Especialidade), ct).ConfigureAwait(false) is { Length: > 0 } doTipo)
        {
            return doTipo;
        }

        return await ContaDoAgendamento.EspecialidadeAsync(dados, profissionalId, ct).ConfigureAwait(false);
    }
}

/// <summary>
/// v93: o "Novo serviço" do tipo Consulta, na tela Serviços e preços, tem como nome a especialidade. Escolhida da lista ou digitada
/// nova, ela passa a existir no cadastro de especialidades (o mesmo que o profissional, o Agendar e os filtros usam).
/// </summary>
public static class CatalogoDeEspecialidades
{
    /// <summary>
    /// A especialidade pelo nome (sem diferença de maiúscula nem de espaço): a que existe (reativada se estava desativada) ou uma nova,
    /// no fim da lista. Só ADICIONA, não salva: quem chama grava no mesmo salvamento do serviço (tudo ou nada) e audita.
    /// </summary>
    public static async Task<EspecialidadeDaClinica> GarantirAsync(IDadosDoFinanceiro dados, string? nome, Autor autor, DateTimeOffset agora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        var limpo = EspecialidadeDaClinica.Limpar(nome);
        var todas = await dados.ListarAsync(dados.Consultar<EspecialidadeDaClinica>(), ct).ConfigureAwait(false);
        if (limpo is not null && todas.FirstOrDefault(e => EspecialidadeDaClinica.MesmoNome(e.Nome, limpo)) is { } existente)
        {
            if (!existente.Ativa) existente.Reativar(autor, agora);
            return existente;
        }

        var ordem = Math.Min(EspecialidadeDaClinica.OrdemMaxima, todas.Count == 0 ? 0 : todas.Max(e => e.Ordem) + 1);
        var nova = EspecialidadeDaClinica.Criar(limpo, null, ordem, autor, agora); // nome vazio ou longo: recusa no campo "nome"
        dados.Adicionar(nova);
        return nova;
    }
}

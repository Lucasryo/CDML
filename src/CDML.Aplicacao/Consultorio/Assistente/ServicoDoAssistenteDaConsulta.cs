using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio.Assistente;

/// <summary>
/// v115, o assistente da consulta sobre o motor: a regra é a de <see cref="ConducaoDoAssistente"/>; aqui só as fontes (o atendimento
/// pela consulta de sempre, que já confere quem lê o prontuário; o cadastro do paciente para o pseudonimizador; as alergias e os
/// problemas) e a trilha, na auditoria do motor. Sem adaptador registrado, o assistente não existe (padrão desligado).
/// </summary>
public sealed class ServicoDoAssistenteDaConsulta(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IConsultasDoConsultorio consultas,
    IConsultasDoClinico clinico, IAssistenteClinico? assistente = null, IServicoDeRecursos? recursos = null)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDoAssistenteDaConsulta
{
    public Task<bool> DisponivelAsync(CancellationToken ct = default) =>
        ConducaoDoAssistente.DisponivelAsync(assistente, Usuario, recursos, LeProntuarioInternoAsync, ct);

    public async Task<PropostaDoAssistente> ProporAsync(PedidoDoAssistenteNaTela pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (assistente is null || !await DisponivelAsync(ct).ConfigureAwait(false))
        {
            return PropostaDoAssistente.Falha(pedido.Caso, DesfechoExterno.NaoConfigurado, "O assistente está desligado para você. Quem liga é a clínica, em Configuração › Recursos.");
        }

        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        // O nome do profissional também sai mascarado ("Dra. Ana pediu…" no rascunho não identifica ninguém lá fora).
        var fontes = new FontesDoAssistente(consultas.AtendimentoAsync,
            async (p, c) => (await IdentificadoresAsync(p, c).ConfigureAwait(false)).ComNomes(eu?.Nome), clinico.ProblemasAsync, AuditarAsync);
        return await ConducaoDoAssistente.ProporAsync(fontes, assistente, pedido, ct).ConfigureAwait(false);
    }

    public async Task RegistrarDecisaoAsync(DecisaoSobreAProposta decisao, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(decisao);
        if (!Usuario.Pode(PermissoesDoAssistente.Usar)) return;
        var (acao, resumo) = ConducaoDoAssistente.Trilha(decisao);
        await AuditarAsync(acao, decisao.AtendimentoId, resumo, ct).ConfigureAwait(false);
    }

    private async Task AuditarAsync(string acao, Guid atendimentoId, string resumo, CancellationToken ct)
    {
        Auditar(acao, nameof(AtendimentoClinico), atendimentoId, resumo);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
    }

    /// <summary>O que o cadastro sabe e identifica o paciente e o responsável: vira marcador antes de o texto sair.</summary>
    private async Task<IdentificadoresDoPaciente> IdentificadoresAsync(Guid pacienteId, CancellationToken ct)
    {
        var c = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Id == pacienteId)
            .Select(x => new { x.Nome, x.NomeFantasia, x.Documento, x.Telefone, x.Email, x.Endereco }), ct).ConfigureAwait(false);
        var f = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(x => x.Id == pacienteId)
            .Select(x => new { x.NomeSocial, x.DataDeNascimento, x.TelefoneSecundario, x.ResponsavelNome, x.ResponsavelTelefone, x.ResponsavelCpf }), ct).ConfigureAwait(false);
        // As carteirinhas do convênio (a da ficha e as que foram nas guias): número de carteira identifica o paciente lá fora.
        var carteirinhas = await Dados.ListarAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(x => x.PacienteId == pacienteId).Select(x => x.Numero).Take(20), ct)
            .ConfigureAwait(false);
        var dasGuias = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.PacienteId == pacienteId && g.Carteirinha != null).Select(g => g.Carteirinha!).Distinct().Take(20), ct)
            .ConfigureAwait(false);
        return new IdentificadoresDoPaciente(
            Lista(c?.Nome, c?.NomeFantasia, f?.NomeSocial, f?.ResponsavelNome),
            [.. Lista(c?.Documento, f?.ResponsavelCpf), .. Lista([.. carteirinhas, .. dasGuias])],
            Lista(c?.Telefone, f?.TelefoneSecundario, f?.ResponsavelTelefone),
            Lista(c?.Email),
            Lista(c?.Endereco),
            f?.DataDeNascimento);
    }

    private static List<string> Lista(params string?[] valores) => valores.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()).ToList();
}

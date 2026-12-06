using System.Globalization;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Consultorio.Assistente;

/// <summary>
/// A regra do assistente da consulta, num lugar só (o motor e a prévia chamam a mesma): quem pode, o que sai (só pseudonimizado e
/// conferido duas vezes), a trilha ANTES do envio e a resposta reidratada como proposta. Nenhum caminho daqui grava no prontuário.
/// </summary>
public static class ConducaoDoAssistente
{
    /// <summary>O maior rascunho aceito: uma evolução longa cabe com folga; o teto segura o custo de um pedido.</summary>
    public const int TamanhoMaximo = 8000;

    /// <summary>O limite do pseudonimizador, dito na tela: nome de terceiro citado no texto livre não está no cadastro e sai como veio.</summary>
    public const string AvisoDeNomes = "Nomes de outras pessoas citadas no texto não são trocados: revise antes de enviar.";

    public const string FraseSemResposta = "Não consegui uma resposta agora. Seu texto está intacto: tente de novo em instantes ou siga sem o assistente.";

    /// <summary>
    /// O padrão seguro: sem adaptador configurado, sem a permissão, sem o serviço de recursos ou com a leitura do recurso falhando, o
    /// assistente NÃO aparece (o contrário do <see cref="RecursoNoMotor"/>, que liga na dúvida: aqui a dúvida não manda texto para fora).
    /// </summary>
    public static async Task<bool> DisponivelAsync(IAssistenteClinico? assistente, IUsuarioAtual usuario, IServicoDeRecursos? recursos,
        Func<CancellationToken, Task<bool>> leProntuario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        ArgumentNullException.ThrowIfNull(leProntuario);
        if (assistente is not { Configurado: true } || recursos is null || !usuario.Pode(PermissoesDoAssistente.Usar)) return false;
        try
        {
            if (!await recursos.EstaLigadoAsync(RecursosDoAssistente.AssistenteDaConsulta, ct).ConfigureAwait(false)) return false;
        }
#pragma warning disable CA1031 // a leitura do recurso que falha desliga o assistente: na dúvida, nada sai do servidor
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
#pragma warning restore CA1031

        return await leProntuario(ct).ConfigureAwait(false);
    }

    public static async Task<PropostaDoAssistente> ProporAsync(FontesDoAssistente fontes, IAssistenteClinico assistente, PedidoDoAssistenteNaTela pedido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fontes);
        ArgumentNullException.ThrowIfNull(assistente);
        ArgumentNullException.ThrowIfNull(pedido);
        var caso = pedido.Caso;
        var rascunho = pedido.Rascunho?.Trim() ?? string.Empty;
        if (rascunho.Length == 0) return Recusa(caso, "Escreva ou dite a evolução primeiro: o assistente organiza o que já está no campo.");
        if (rascunho.Length > TamanhoMaximo) return Recusa(caso, $"O texto passa de {TamanhoMaximo.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))} caracteres. Use o assistente em partes menores.");

        var atendimento = await fontes.Atendimento(pedido.AtendimentoId, ct).ConfigureAwait(false);
        if (atendimento is not { PodeEditar: true })
        {
            return Recusa(caso, "O assistente vale só no seu atendimento em curso. Abra o atendimento de novo pela agenda.");
        }

        var ids = (await fontes.Identificadores(atendimento.PacienteId, ct).ConfigureAwait(false)).ComNomes(atendimento.Paciente, atendimento.Profissional);
        var pseudonimo = new Pseudonimizador(ids);
        var saida = await MontarAsync(fontes, pseudonimo, atendimento, caso, rascunho, ct).ConfigureAwait(false);
        string[] tudo = [saida.Rascunho, .. saida.Alergias, .. saida.Problemas, .. saida.Medicamentos];
        if (tudo.Any(pseudonimo.RestaIdentificador))
        {
            return Recusa(caso, "Não enviei: sobrou no texto um dado que identifica o paciente. Tire o nome ou o número e tente de novo.");
        }

        // A trilha antes do envio: se ela não grava, nada sai (quem, quando, o caso e o tamanho; nunca o texto).
        await fontes.Auditar("assistente.enviado", atendimento.Id,
            $"Assistente da consulta: {Nome(caso)}, {rascunho.Length} caracteres, {(pseudonimo.Marcadores == 1 ? "1 dado trocado" : $"{pseudonimo.Marcadores} dados trocados")} por marcador, para {assistente.Fornecedor}", ct)
            .ConfigureAwait(false);

        RespostaDoAssistente resposta;
        try
        {
            resposta = await assistente.PedirAsync(saida, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // falha do adaptador é "não sei": o rascunho fica como estava
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return PropostaDoAssistente.Falha(caso, DesfechoExterno.NaoSeSabe, FraseSemResposta);
        }
#pragma warning restore CA1031

        return Reidratar(caso, resposta, pseudonimo);
    }

    /// <summary>O texto que entra na evolução se o médico usar a proposta.</summary>
    public static string TextoDoSoap(SoapProposto soap)
    {
        ArgumentNullException.ThrowIfNull(soap);
        return $"S: {soap.Subjetivo.Trim()}\nO: {soap.Objetivo.Trim()}\nA: {soap.Avaliacao.Trim()}\nP: {soap.Plano.Trim()}";
    }

    public static string TextoDosPontos(IReadOnlyList<PontoProposto> pontos)
    {
        ArgumentNullException.ThrowIfNull(pontos);
        return "Pontos de atenção:\n" + string.Join('\n', pontos.Select(p => "- " + p.Texto.Trim()));
    }

    public static string Nome(CasoDoAssistente caso) => caso == CasoDoAssistente.OrganizarEmSoap ? "Organizar em SOAP" : "Pontos de atenção";

    /// <summary>O resumo da decisão para a trilha: sem o texto, só o caso, a decisão e o tamanho.</summary>
    public static (string Acao, string Resumo) Trilha(DecisaoSobreAProposta d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var (acao, verbo) = d.Decisao switch
        {
            DecisaoDoMedico.Usou => ("assistente.usado", "usada como veio"),
            DecisaoDoMedico.Editou => ("assistente.editado", "editada e usada"),
            _ => ("assistente.descartado", "descartada"),
        };
        return (acao, $"Assistente da consulta: proposta de {Nome(d.Caso)} {verbo}" + (d.Decisao == DecisaoDoMedico.Descartou ? "" : $" ({d.TamanhoDoTexto} caracteres)"));
    }

    private static async Task<PedidoAoAssistente> MontarAsync(FontesDoAssistente fontes, Pseudonimizador p, AtendimentoNaTela atendimento, CasoDoAssistente caso,
        string rascunho, CancellationToken ct)
    {
        if (caso != CasoDoAssistente.PontosDeAtencao) return new PedidoAoAssistente(caso, p.Pseudonimizar(rascunho), [], [], []);

        // Pontos de atenção: as alergias e os problemas ATIVOS do prontuário e os itens das receitas deste atendimento.
        var problemas = await fontes.Problemas(atendimento.PacienteId, ct).ConfigureAwait(false);
        var ativos = problemas.Where(x => x.Situacao == SituacaoDoProblema.Ativo).ToList();
        return new PedidoAoAssistente(caso, p.Pseudonimizar(rascunho),
            ativos.Where(x => x.Tipo == TipoDeProblema.Alergia).Select(x => p.Pseudonimizar(x.Descricao)).ToList(),
            ativos.Where(x => x.Tipo == TipoDeProblema.Problema).Select(x => p.Pseudonimizar(x.Descricao)).ToList(),
            atendimento.Prescricoes.SelectMany(r => r.Itens).Select(p.Pseudonimizar).Distinct().ToList());
    }

    private static PropostaDoAssistente Reidratar(CasoDoAssistente caso, RespostaDoAssistente r, Pseudonimizador p)
    {
        if (r.Desfecho != DesfechoExterno.Sucesso)
        {
            var frase = r.Desfecho switch
            {
                DesfechoExterno.Recusado => r.Mensagem ?? "O assistente não aceitou este texto. Seu texto está intacto.",
                DesfechoExterno.NaoConfigurado => "O assistente não está configurado nesta instalação. Siga sem ele.",
                _ => FraseSemResposta,
            };
            return PropostaDoAssistente.Falha(caso, r.Desfecho, frase);
        }

        if (caso == CasoDoAssistente.OrganizarEmSoap)
        {
            if (r.Soap is not { } s) return PropostaDoAssistente.Falha(caso, DesfechoExterno.NaoSeSabe, FraseSemResposta);
            var soap = new SoapProposto(p.Reidratar(s.Subjetivo), p.Reidratar(s.Objetivo), p.Reidratar(s.Avaliacao), p.Reidratar(s.Plano));
            return new PropostaDoAssistente(caso, DesfechoExterno.Sucesso, TextoDoSoap(soap), soap, [], null);
        }

        var pontos = r.Pontos.Where(x => !string.IsNullOrWhiteSpace(x.Texto)).Select(x => new PontoProposto(x.Tipo, p.Reidratar(x.Texto))).ToList();
        return pontos.Count == 0
            ? new PropostaDoAssistente(caso, DesfechoExterno.Sucesso, null, null, [], "Nenhum ponto a conferir encontrado neste texto. A conferência continua sendo sua.")
            : new PropostaDoAssistente(caso, DesfechoExterno.Sucesso, TextoDosPontos(pontos), null, pontos, null);
    }

    private static PropostaDoAssistente Recusa(CasoDoAssistente caso, string frase) => PropostaDoAssistente.Falha(caso, DesfechoExterno.Recusado, frase);
}

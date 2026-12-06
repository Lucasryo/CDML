using System.Globalization;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.ComandoDaAgenda;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Moldura;

namespace CDML.Web.Ligacoes;

/// <summary>Uma escolha do comando com o endereço da Agenda que abre o pop-out de sempre já preenchido.</summary>
public sealed record EscolhaDoComandoNaTela(OpcaoDoComando Opcao, string Href);

/// <summary>O comando resolvido, pronto para o Ctrl K: como foi entendido, as escolhas com o endereço e o que ficou em dúvida.</summary>
public sealed record ComandoDaAgendaNaTela(ComandoResolvido Resolvido, IReadOnlyList<EscolhaDoComandoNaTela> Escolhas);

/// <summary>Agenda por comando escrito no Ctrl K (Moldura/Comando e RespostaDaAgenda).</summary>
public interface IComandoDaAgendaNaTela
{
    /// <summary>Nulo: a frase não é comando da agenda, o recurso "Pergunte ao CDML" está desligado, ou a pessoa não pode marcar nem abrir a Agenda.</summary>
    Task<ComandoDaAgendaNaTela?> ResolverAsync(string? frase, CancellationToken ct = default);
}

/// <summary>
/// Sobre IServicoDoComandoDaAgenda: só traduz cada escolha no endereço da Agenda e confere as duas portas da moldura (o recurso ligado
/// e a permissão da rota), como a resposta do "Pergunte ao CDML". O endereço leva os Ids, o dia e a hora; nunca o nome do paciente (o
/// que é para conferir vai pelo <see cref="ComandoDaAgendaPendente"/>, na memória do circuito).
/// </summary>
public sealed class ComandoDaAgendaSobreOMotor(IServicoDoComandoDaAgenda servico, IUsuarioAtual usuario, IServicoDeRecursos recursos) : IComandoDaAgendaNaTela
{
    public const string Agenda = "recepcao/agenda";

    public async Task<ComandoDaAgendaNaTela?> ResolverAsync(string? frase, CancellationToken ct = default)
    {
        if (!InterpretadorDoComandoDaAgenda.EhComando(frase)) return null;
        if (!await recursos.EstaLigadoAsync(RecursosDoDesign.PergunteAoCdml, ct)) return null;
        if (!PermissaoDasTelas.PodeAbrir(usuario, Agenda) || !RotasDosRecursos.Abre(Agenda, await recursos.DesligadosAsync(ct))) return null;
        if (await servico.ResolverAsync(frase, ct) is not { } r) return null;
        return new ComandoDaAgendaNaTela(r, r.Opcoes.Select(o => new EscolhaDoComandoNaTela(o, Href(o.Preenchimento))).ToList());
    }

    /// <summary>O endereço que a Agenda já entende (?acao=agendar, encaixe, remarcar, cancelar), com "comando=1": o que veio do comando se confere lá.</summary>
    public static string Href(PreenchimentoDoComando p)
    {
        ArgumentNullException.ThrowIfNull(p);
        static string? Dia(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        static string? Hora(TimeOnly? h) => h?.ToString("HH:mm", CultureInfo.InvariantCulture);
        var partes = p.Intencao switch
        {
            IntencaoDoComando.Remarcar => new (string, string?)[] { ("acao", "remarcar"), ("ag", p.AgendamentoId?.ToString()), ("dia", Dia(p.DiaDoAgendamento)), ("novodia", Dia(p.Dia)), ("novahora", Hora(p.Hora)) },
            IntencaoDoComando.Desmarcar => [("acao", "cancelar"), ("ag", p.AgendamentoId?.ToString()), ("dia", Dia(p.DiaDoAgendamento))],
            _ => [("acao", p.Intencao == IntencaoDoComando.Encaixar ? "encaixe" : "agendar"), ("paciente", p.PacienteId?.ToString()), ("profissional", p.ProfissionalId?.ToString()),
                ("dia", Dia(p.Dia)), ("hora", Hora(p.Hora)), ("retorno", p.Retorno ? "1" : null)],
        };
        return $"{Agenda}?{string.Join('&', partes.Append(("comando", "1")).Where(x => x.Item2 is not null).Select(x => $"{x.Item1}={x.Item2}"))}";
    }
}

/// <summary>
/// O que veio do comando para a Agenda destacar ao abrir o pop-out: guardado pelo Ctrl K no clique e tomado UMA vez pela Agenda (no
/// circuito, por pessoa). Fica fora do endereço: o nome que a pessoa digitou não vai para o histórico do navegador nem para o registro.
/// </summary>
public sealed class ComandoDaAgendaPendente
{
    private PreenchimentoDoComando? _guardado;

    public void Guardar(PreenchimentoDoComando preenchimento) => _guardado = preenchimento;

    /// <summary>O preenchimento guardado, se é o do ato e do horário pedidos; tomado, sai (o F5 e o voltar não o trazem de novo).</summary>
    public PreenchimentoDoComando? Tomar(Func<PreenchimentoDoComando, bool> confere)
    {
        ArgumentNullException.ThrowIfNull(confere);
        var p = _guardado;
        _guardado = null;
        return p is not null && confere(p) ? p : null;
    }
}

/// <summary>O "confira" do comando nas linhas de conferência dos pop-outs (o visto ou o alerta, com o texto: estado nunca só por cor).</summary>
public static class ConferirDoComando
{
    public static IReadOnlyList<CDML.Web.Design.ItemConferido> Itens(IReadOnlyList<ConferenciaDoComando> itens) =>
        [.. itens.Select(i => new CDML.Web.Design.ItemConferido(i.Texto, i.Apoio, i.Ok))];
}

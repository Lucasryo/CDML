using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Design;

namespace CDML.Web.Telas.Recepcao;

/// <summary>Os textos e os tons da mesa da secretária, num lugar só (a regra é do motor; aqui só a cara).</summary>
public static class RotulosDaMesa
{
    /// <summary>O tom do selo do profissional: a cor só diz o estado.</summary>
    public static string Tom(SituacaoDoProfissional s) => s.Estado switch
    {
        EstadoDoProfissional.Atrasado => "atencao",
        EstadoDoProfissional.AvisouAtraso => "atencao",
        EstadoDoProfissional.NaoVem => "erro",
        EstadoDoProfissional.Presente => "sucesso",
        EstadoDoProfissional.EmPausa => "info",
        _ => string.Empty,
    };

    public static string Estado(SituacaoDoProfissional s) => RegrasDaPresenca.Rotulo(s);

    /// <summary>"08:00–17:00" ou "a partir de 08:00".</summary>
    public static string Horario(ProfissionalNoDia p) => p switch
    {
        { Comeca: { } de, Termina: { } ate } => $"{de:HH\\:mm}–{ate:HH\\:mm}",
        { Comeca: { } de } => $"a partir de {de:HH\\:mm}",
        _ => "sem horário hoje",
    };

    /// <summary>"12 de 16 · 1 encaixe · 4 livres".</summary>
    public static string Ocupacao(OcupacaoDoDia o)
    {
        var partes = new List<string> { o.Horarios > 0 ? $"{o.Marcados} de {o.Horarios}" : Formato.Quantos(o.Marcados, "marcado", "marcados") };
        if (o.Encaixes > 0) partes.Add(Formato.Quantos(o.Encaixes, "encaixe", "encaixes"));
        partes.Add(o.Livres == 0 ? "nenhum livre" : Formato.Quantos(o.Livres, "livre", "livres"));
        return string.Join(" · ", partes);
    }

    /// <summary>O próximo movimento natural do profissional (é a ação principal do pop-out).</summary>
    public static MovimentoDoProfissional? Proximo(SituacaoDoProfissional s) => s.Estado switch
    {
        EstadoDoProfissional.Presente => null,
        EstadoDoProfissional.EmPausa => MovimentoDoProfissional.VoltouDaPausa,
        EstadoDoProfissional.NaoAtendeHoje => MovimentoDoProfissional.Chegou,
        _ => MovimentoDoProfissional.Chegou,
    };

    /// <summary>Os movimentos que fazem sentido agora (a regra confere de novo ao gravar).</summary>
    public static IReadOnlyList<MovimentoDoProfissional> Possiveis(SituacaoDoProfissional s) => s.Estado switch
    {
        EstadoDoProfissional.Presente => [MovimentoDoProfissional.SaiuParaPausa, MovimentoDoProfissional.FoiEmbora],
        EstadoDoProfissional.EmPausa => [MovimentoDoProfissional.VoltouDaPausa, MovimentoDoProfissional.FoiEmbora],
        _ => [MovimentoDoProfissional.Chegou],
    };

    public static string Botao(MovimentoDoProfissional m) => m switch
    {
        MovimentoDoProfissional.Chegou => "Registrar chegada",
        MovimentoDoProfissional.SaiuParaPausa => "Saiu para a pausa",
        MovimentoDoProfissional.VoltouDaPausa => "Voltou da pausa",
        _ => "Foi embora",
    };

    public static string Chave(MovimentoDoProfissional m) => m switch
    {
        MovimentoDoProfissional.Chegou => "chegou",
        MovimentoDoProfissional.SaiuParaPausa => "pausa",
        MovimentoDoProfissional.VoltouDaPausa => "voltou",
        _ => "foi-embora",
    };

    public static string Tom(DecisaoSobreAfetado? d) => d switch
    {
        DecisaoSobreAfetado.Mantido => "info",
        DecisaoSobreAfetado.Remarcado => "sucesso",
        DecisaoSobreAfetado.Cancelado => "erro",
        _ => "atencao",
    };

    public static string Decisao(AfetadoNaTela a) => a.Decisao is { } d ? ImprevistoDoProfissional.Rotulo(d)
        : a.SituacaoAgora is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado or SituacaoDoAgendamento.Chegou ? "Sem decisão"
        : RotulosDaRecepcao.De(a.SituacaoAgora);

    /// <summary>"Avisado por telefone às 08:20", "Não atendeu (telefone, 08:25)" ou nulo (ainda não tentou).</summary>
    public static string? Aviso(AfetadoNaTela a) => a switch
    {
        { Falou: true, MeioDoAviso: { } m, AvisadoEm: { } em } => $"Avisado: {ContatoDoAgendamento.Rotulo(m).ToLowerInvariant()}, {Formato.Hora(em)}",
        { Falou: false, MeioDoAviso: { } m, AvisadoEm: { } em } => $"Sem resposta: {ContatoDoAgendamento.Rotulo(m).ToLowerInvariant()}, {Formato.Hora(em)}",
        _ => null,
    };

    public static string Classe(SituacaoDoAgendamento? s) => s switch
    {
        SituacaoDoAgendamento.Chegou => "trecho--chegou",
        SituacaoDoAgendamento.EmAtendimento => "trecho--ematendimento",
        SituacaoDoAgendamento.Atendido => "trecho--atendido",
        SituacaoDoAgendamento.Faltou => "trecho--faltou",
        _ => string.Empty,
    };

    /// <summary>A posição no eixo, em porcentagem (invariante: vai no style como dado).</summary>
    public static string Pct(double v) => Math.Clamp(v, 0, 100).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%";
}

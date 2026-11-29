namespace CDML.Web.Moldura;

/// <summary>
/// A porta "A clínica" (v93, adendo A do dono: "tudo perto um do outro"): como a clínica funciona, num lugar só. Declarada pelo
/// Design num arquivo próprio para que Clínica (Dados e timbre, Horário e feriados, Salas) e Financeiro (Recebimentos) só a
/// usem nas telas (<c>&lt;PortaComVisoes Grupo="PortasDaConfiguracao.AClinica" Ativa="..." /&gt;</c>), sem disputar o arquivo (lição 9).
/// </summary>
public static class PortasDaConfiguracao
{
    public static readonly GrupoDeVisoes AClinica = new("a-clinica", "A clínica",
    [
        new("dados", "Dados e timbre", "configuracao/a-clinica"),
        new("horario", "Horário e feriados", "configuracao/a-clinica/horario"),
        new("salas", "Salas", "configuracao/a-clinica/salas"),
        new("recebimentos", "Recebimentos", "configuracao/a-clinica/recebimentos"),
    ]);

    public static IReadOnlyList<GrupoDeVisoes> Todos { get; } = [AClinica];
}

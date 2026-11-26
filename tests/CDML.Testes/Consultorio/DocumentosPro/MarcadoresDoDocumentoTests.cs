using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio.DocumentosPro;

/// <summary>Os marcadores dos documentos profissionais (dono, 26/11/2026): a regra pura que a prévia e a emissão usam. Dados fictícios.</summary>
public class MarcadoresDoDocumentoTests
{
    private static readonly FichaNoDocumento Ficha = new(Guid.Empty, "Paciente Inventada",
    [
        new("nome", "Nome", "Paciente Inventada", false, null),
        new("idade", "Idade", "36 anos", false, null),
        new("cpf", "CPF", null, true, "/pacientes/x"),
        new(MarcadoresDoDocumento.Endereco, "Endereço", null, true, "/pacientes/x"),
        new(MarcadoresDoDocumento.Convenio, "Convênio e carteirinha", "Convênio Fictício E · carteirinha 0000", false, null),
    ]);

    [Fact]
    public void Troca_os_marcadores_com_acento_ou_sem_e_marca_o_que_falta_uma_vez()
    {
        var r = MarcadoresDoDocumento.Preencher("{Nome} ({IDADE}), CPF {cpf}, mora em {endereço}; {endereco}. {convênio}. {profissional}, {data}.",
            Ficha.Valores("Dra. Exemplo", new DateOnly(2026, 11, 26)));

        r.Texto.Should().Be("Paciente Inventada (36 anos), CPF [falta CPF], mora em [falta Endereço]; [falta Endereço]. Convênio Fictício E · carteirinha 0000. Dra. Exemplo, 26/11/2026.");
        r.Faltando.Should().Equal("CPF", "Endereço");
    }

    [Fact]
    public void Cid_sem_autorizacao_dias_e_exames_fora_do_tipo_somem_sem_falta()
    {
        var r = MarcadoresDoDocumento.Preencher("CID {cid}. Afastamento: {dias}. Exames: {exames}. {data do atendimento}", Ficha.Valores("Dra.", new DateOnly(2026, 11, 26)));
        r.Texto.Should().Be("CID . Afastamento: . Exames: . ");
        r.Faltando.Should().BeEmpty("o CID sem autorização nunca aparece, nem como falta");

        var atestado = MarcadoresDoDocumento.Preencher("{dias de afastamento} · CID {CID}", Ficha.Valores("Dra.", new DateOnly(2026, 11, 26), "M54.5", 1));
        atestado.Texto.Should().Be("1 (um) dia · CID M54.5");
        MarcadoresDoDocumento.Preencher("{exames}", Ficha.Valores("Dra.", new DateOnly(2026, 11, 26), exames: ["Hemograma", " ", "Glicemia "])).Texto
            .Should().Be("Hemograma\nGlicemia");
    }

    [Fact]
    public void Os_antigos_continuam_e_o_desconhecido_fica_como_esta()
    {
        var r = MarcadoresDoDocumento.Preencher("{paciente} em {data de hoje}; {cor favorita}; {", Ficha.Valores("Dra.", new DateOnly(2026, 11, 26)));
        r.Texto.Should().Be("Paciente Inventada em 26/11/2026; {cor favorita}; {");
        MarcadoresDoDocumento.Preencher(null, new Dictionary<string, string?>()).Texto.Should().BeEmpty();
        MarcadoresDoDocumento.Todos.Select(t => t.Marcador).Should().Contain(["nome", "cpf", "endereço", "convênio", "cid", "dias", "exames"]);
    }
}

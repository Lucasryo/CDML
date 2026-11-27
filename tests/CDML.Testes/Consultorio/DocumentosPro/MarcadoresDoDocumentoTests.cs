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
    public void Escreve_os_dados_com_acento_ou_sem_e_o_que_falta_some_do_texto_e_vai_so_para_a_lista()
    {
        // Dono (27/11): nenhuma chave nem "[falta X]" em tela; o que falta é aviso ao lado.
        var r = MarcadoresDoDocumento.Preencher("{Nome} ({IDADE}), CPF {cpf}, mora em {endereço}. {endereco} {convênio}. {profissional}, {data}.",
            Ficha.Valores("Dra. Exemplo", new DateOnly(2026, 11, 26)));

        r.Texto.Should().Be("Paciente Inventada (36 anos), CPF, mora em. Convênio Fictício E · carteirinha 0000. Dra. Exemplo, 26/11/2026.");
        r.Texto.Should().NotContain("{").And.NotContain("[falta");
        r.Faltando.Should().Equal("CPF", "Endereço");
    }

    [Fact]
    public void Modelo_em_pedacos_com_etiquetas_de_nome_humano_e_o_antigo_convertido_na_leitura()
    {
        var pedacos = MarcadoresDoDocumento.EmPedacos("Declaro que {paciente}, CPF {Cpf}, nascida em {Data de nascimento}, mora em {endereco}. {cor favorita}");
        pedacos.Select(p => p.EhCampo ? $"[{p.Rotulo}]" : p.Texto).Should().Equal(
            "Declaro que ", "[Nome do paciente]", ", CPF ", "[CPF]", ", nascida em ", "[Data de nascimento]", ", mora em ", "[Endereço]", ". {cor favorita}");
        pedacos.Where(p => p.EhCampo).Select(p => p.Campo).Should().Equal("nome", "cpf", "nascimento", "endereço");

        MarcadoresDoDocumento.DePedacos(pedacos).Should().Be("Declaro que {nome}, CPF {cpf}, nascida em {nascimento}, mora em {endereço}. {cor favorita}");
        MarcadoresDoDocumento.Normalizar("{paciente} em {data de hoje}").Should().Be("{nome} em {data}");
        MarcadoresDoDocumento.DePedacos([PedacoDoModelo.DeTexto("Paciente: "), PedacoDoModelo.DoCampo("Nome do paciente")]).Should().Be("Paciente: {nome}");
        FluentActions.Invoking(() => MarcadoresDoDocumento.DePedacos([new PedacoDoModelo(null, "inventado", "Inventado")])).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Cid_sem_autorizacao_dias_e_exames_fora_do_tipo_somem_sem_falta()
    {
        var r = MarcadoresDoDocumento.Preencher("CID {cid}. Afastamento: {dias}. Exames: {exames}. {data do atendimento}", Ficha.Valores("Dra.", new DateOnly(2026, 11, 26)));
        r.Texto.Should().Be("CID. Afastamento:. Exames:.");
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

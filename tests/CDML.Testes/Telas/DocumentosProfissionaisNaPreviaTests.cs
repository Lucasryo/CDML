using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Documentos profissionais na prévia (dono, 26/11/2026; dados fictícios): o Master escolhe quem assina e emite em nome da Dra. Lívia;
/// ela recebe o aviso no sino. A Dra. emite só por si.
/// </summary>
public class DocumentosProfissionaisNaPreviaTests : ContextoDasTelas
{
    private IDocumentosProfissionais Pro => Services.GetRequiredService<IDocumentosProfissionais>();

    [Fact]
    public async Task O_Master_escolhe_a_Dra_Livia_emite_em_nome_dela_e_ela_ve_no_sino()
    {
        VerComoMaster();
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var quem = await Pro.AssinantesAsync(paciente.PacienteId);
        (quem.PodeEmitir, quem.PodeEscolher).Should().Be((true, true));
        var livia = quem.Assinantes.Single(x => x.Nome == "Dra. Lívia Moraes");
        livia.Conselho.Should().StartWith("CRM ");
        (await Pro.FichaAsync(paciente.PacienteId, null))!.Nome.Should().Be(paciente.Nome);

        var laudo = await Services.GetRequiredService<IDocumentosNaTela>().EmitirSemAtendimentoAsync(paciente.PacienteId,
            new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Laudo fictício da prévia."), livia.ProfissionalId);
        laudo.Resultado.Ok.Should().BeTrue(laudo.Resultado.Mensagem);
        laudo.Documento!.Profissional.Should().Be("Dra. Lívia Moraes", "a folha sai com quem assina");
        var atestado = await Services.GetRequiredService<IConsultorioNaTela>().EmitirAtestadoSemAtendimentoAsync(paciente.PacienteId,
            new AtestadoInformado(1, null, false, null), livia.ProfissionalId);
        atestado.Resultado.Ok.Should().BeTrue(atestado.Resultado.Mensagem);

        VerComoProfissional();
        var dela = await Pro.AssinantesAsync(paciente.PacienteId);
        (dela.PodeEmitir, dela.PodeEscolher).Should().Be((true, false), "a Dra. emite só por si");
        var emNome = await Pro.EmitidosEmMeuNomeAsync(true);
        emNome.Should().HaveCountGreaterThanOrEqualTo(3, "o laudo da semente, o laudo e o atestado de agora");
        emNome.Should().Contain(d => d.Paciente == paciente.Nome && d.Tipo == TipoNaCentral.Atestado);
        var sino = await Services.GetRequiredService<IAvisosDaCentral>().LerAsync();
        sino.Itens.Should().Contain(i => i.Chave == "consultorio:documentos-em-meu-nome" && i.Quantidade == emNome.Count);

        (await Pro.MarcarComoVistosAsync()).Sucesso.Should().BeTrue();
        (await Pro.EmitidosEmMeuNomeAsync(true)).Should().BeEmpty();
    }

    [Fact]
    public async Task O_laudo_emitido_pelo_profissional_sai_com_os_marcadores_preenchidos_e_nunca_com_chaves()
    {
        // Achado do Qualidade (26/11): a prévia mostrava o nome, mas a folha emitida saía com "{nome}, {idade}" crus.
        VerComoProfissional();
        var bento = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Bento Arruda"))[0];
        var laudo = await Services.GetRequiredService<IDocumentosNaTela>().EmitirSemAtendimentoAsync(bento.PacienteId,
            new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Laudo fictício do robô: paciente {nome}, {idade}, avaliado nesta data. CPF {cpf}. {profissional}."));
        laudo.Resultado.Ok.Should().BeTrue(laudo.Resultado.Mensagem);
        var texto = (await Services.GetRequiredService<IDocumentosNaTela>().DocumentoAsync(laudo.Resultado.Id!.Value))!.Texto;
        texto.Should().NotContain("{").And.StartWith($"Laudo fictício do robô: paciente {bento.Nome}, 85 anos, avaliado nesta data.")
            .And.EndWith("Dra. Lívia Moraes.");
    }

    [Fact]
    public async Task Endereco_faltando_aparece_uma_vez_com_o_atalho_para_a_ficha_e_aceita_as_duas_grafias()
    {
        // Achado do Qualidade (26/11): "endereco" na ficha × "endereço" no menu; o aviso e o "Completar a ficha" não apareciam.
        VerComoProfissional();
        var bento = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Bento Arruda"))[0];
        var ficha = (await Pro.FichaAsync(bento.PacienteId, null))!;
        var endereco = ficha.Faltando.Single(f => MarcadoresDoDocumento.Chave(f.Marcador) == MarcadoresDoDocumento.Chave("endereco"));
        (endereco.Marcador, endereco.Rotulo, endereco.OndeCompletar).Should().Be(("endereço", "Endereço", $"/pacientes/{bento.PacienteId}"));
        MarcadoresDoDocumento.Todos.Should().Contain(t => t.Marcador == endereco.Marcador, "a ficha e o menu usam a mesma chave");

        var preenchido = MarcadoresDoDocumento.Preencher("{endereço} e {endereco}", ficha.Valores("Dra. Lívia Moraes", new DateOnly(2026, 11, 12)));
        (preenchido.Texto, preenchido.Faltando.Single()).Should().Be((" e", "Endereço"), "o que falta some do texto e vai só para a lista (dono, 27/11)");
        var preparado = (await Pro.PrepararTextoAsync(bento.PacienteId, "Paciente {nome}, residente em {endereço}."))!;
        preparado.Texto.Should().Be($"Paciente {bento.Nome}, residente em.");
        preparado.Faltando.Should().ContainSingle(f => f.Rotulo == "Endereço" && f.OndeCompletar == $"/pacientes/{bento.PacienteId}");
    }
}

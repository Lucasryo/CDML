using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// v111, laudo inteligente, sobre o motor e um PostgreSQL de verdade (dados fictícios): as medidas ficam guardadas junto do laudo
/// (coluna JSON anulável), só as que o texto final traz, e voltam na leitura; os laudos anteriores com medidas só chegam a quem lê
/// o prontuário, e só o laudo que entra na comparação fica em "Quem leu o prontuário", sem o conteúdo clínico. Com o recurso
/// desligado, o motor não guarda nem devolve medidas.
/// </summary>
public partial class DocumentosNoBancoTests
{
    private static MedidasDosLaudos Medidas(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private sealed class SemMedidasNoLaudo : CDML.Aplicacao.Recursos.IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(chave != CDML.Dominio.Recursos.RecursosDoLaudo.MedidasNoLaudo);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { CDML.Dominio.Recursos.RecursosDoLaudo.MedidasNoLaudo });
    }

    private static MedidaDoLaudo MedidaDe(EstruturaDoLaudo e, string digitado) => FrasesDoLaudo.Calcular(e, digitado).Calculada!.Medida;

    private static readonly EstruturaDoLaudo NoduloDoTeste = EstruturasDoLaudo.Livre("Nódulo")!;

    [FatoComBanco]
    public async Task V111_as_medidas_do_laudo_ficam_guardadas_com_ele_e_voltam_na_leitura()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var tireoide = EstruturasDoLaudo.DoTitulo("Ultrassonografia da tireoide");
        var medidas = new[] { MedidaDe(tireoide[0], "4,2 x 1,8 x 1,5"), MedidaDe(NoduloDoTeste, "8 mm") };
        const string texto = "Lobo direito medindo 4,2 × 1,8 × 1,5 cm, com volume estimado de 5,9 cm³. Nódulo medindo 8 mm.";

        var laudo = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, "Ultrassonografia da tireoide", texto, Medidas: medidas));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        laudo.Valor!.Texto.Should().Be(texto, "a folha leva só o texto que o médico inseriu; as medidas não viram tabela");
        laudo.Valor.Medidas.Should().BeEquivalentTo(medidas, o => o.WithStrictOrdering());

        var gravado = await a.Banco().Set<DocumentoClinico>().AsNoTracking().SingleAsync(d => d.Id == laudo.Valor.Id);
        MedidasGuardadas.DoJson(gravado.Medidas).Should().BeEquivalentTo(medidas, o => o.WithStrictOrdering(), "o banco guarda os eixos em mm e a unidade em que o médico escreveu");
        var relido = (await Leituras(a).DocumentoAsync(laudo.Valor.Id))!;
        relido.Medidas![0].Volume.Should().Be(5.9m);

        // Só o que o laudo diz: a medida que o médico não inseriu, ou inseriu e depois alterou no texto, não fica guardada.
        var soOLobo = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, "Ultrassonografia da tireoide",
            "Lobo direito medindo 4,2 × 1,8 × 1,5 cm, com volume estimado de 5,9 cm³.", Medidas: medidas));
        soOLobo.Valor!.Medidas!.Select(m => m.Chave).Should().Equal(["lobo-direito"], "o nódulo foi medido no painel, mas não entrou no texto");
        MedidasGuardadas.DoJson((await a.Banco().Set<DocumentoClinico>().AsNoTracking().SingleAsync(d => d.Id == soOLobo.Valor.Id)).Medidas)
            .Select(m => m.Chave).Should().Equal("lobo-direito");
        var alterado = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, "Ultrassonografia da tireoide",
            "Lobo direito medindo 4,5 × 1,8 × 1,5 cm, com volume estimado de 6,4 cm³.", Medidas: medidas));
        alterado.Sucesso.Should().BeTrue(alterado.Mensagem);
        (await a.Banco().Set<DocumentoClinico>().AsNoTracking().SingleAsync(d => d.Id == alterado.Valor!.Id)).Medidas
            .Should().BeNull("o médico mudou o eixo no texto: o guardado não pode dizer outra coisa que a folha");

        var semMedidas = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Laudo livre."));
        (await a.Banco().Set<DocumentoClinico>().AsNoTracking().SingleAsync(d => d.Id == semMedidas.Valor!.Id)).Medidas.Should().BeNull("sem medida, a coluna fica nula");
        var encaminhamento = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente,
            new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Texto: texto, Especialidade: "Endocrinologia", Medidas: medidas));
        encaminhamento.Sucesso.Should().BeTrue(encaminhamento.Mensagem);
        (await a.Banco().Set<DocumentoClinico>().AsNoTracking().SingleAsync(d => d.Id == encaminhamento.Valor!.Id)).Medidas.Should().BeNull("só o laudo guarda medidas");
    }

    [FatoComBanco]
    public async Task V111_os_laudos_anteriores_com_medidas_so_chegam_a_quem_le_o_prontuario_e_a_leitura_fica_registrada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        (await Medidas(a).AnterioresAsync(c.Paciente)).Should().BeEmpty("paciente sem laudo com medidas: nada a comparar");
        (await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Laudo sem medidas."))).Sucesso.Should().BeTrue();
        var comMedidas = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente,
            new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Nódulo medindo 8 mm.", Medidas: [MedidaDe(NoduloDoTeste, "8 mm")]));
        comMedidas.Sucesso.Should().BeTrue(comMedidas.Mensagem);
        var cancelado = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente,
            new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Nódulo medindo 30 mm.", Medidas: [MedidaDe(NoduloDoTeste, "30 mm")]));
        var banco = a.Banco();
        var central = await banco.Set<DocumentoNaCentralDeDocumentos>().SingleAsync(d => d.OrigemId == cancelado.Valor!.Id);
        central.Cancelar("Emitido para a paciente errada", new Autor(c.Usuario, "Dra. Ana Exemplo"), a.Relogio.Agora);
        await banco.SaveChangesAsync();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == comMedidas.Valor!.Id)).Should().Be(0);

        // Quem não lê o prontuário não recebe nada, não registra nada, e nada é registrado como lido.
        Recepcao(c);
        (await Medidas(a).AnterioresAsync(c.Paciente)).Should().BeEmpty("a recepção não lê o prontuário");
        (await Medidas(a).RegistrarComparacaoAsync(c.Paciente, comMedidas.Valor!.Id)).Should().BeFalse();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == comMedidas.Valor!.Id)).Should().Be(0);

        // O colega lê o prontuário (a mesma regra do documento): recebe as medidas. Listar não é ler: só o laudo que entra na
        // comparação fica em "Quem leu o prontuário".
        Colega(c);
        var anteriores = await Medidas(a).AnterioresAsync(c.Paciente);
        anteriores.Should().ContainSingle("o laudo sem medidas e o cancelado ficam de fora");
        (anteriores[0].DocumentoId, anteriores[0].Data).Should().Be((comMedidas.Valor!.Id, Hoje));
        var comparacao = FrasesDoLaudo.Comparar(MedidaDe(NoduloDoTeste, "11 mm"), anteriores)!;
        comparacao.Linha.Should().Be("Nódulo: 8 mm em 11/2026 → 11 mm hoje (+3 mm, +38%)");
        comparacao.DocumentoId.Should().Be(comMedidas.Valor.Id);
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == comMedidas.Valor.Id)).Should().Be(0, "sem comparação à vista, nada foi lido");

        (await Medidas(a).RegistrarComparacaoAsync(c.Paciente, comparacao.DocumentoId)).Should().BeTrue();
        var leitura = await a.Banco().Set<LeituraDoProntuario>().AsNoTracking().SingleAsync(l => l.ReferenciaId == comMedidas.Valor.Id);
        (leitura.PacienteId, leitura.Onde, leitura.UsuarioId).Should().Be((c.Paciente, OndeFoiLido.Documento, (Guid?)c.OutroUsuario));
        leitura.Detalhe.Should().Be($"Laudo {comMedidas.Valor.Codigo}: medidas comparadas", "o registro diz qual documento, nunca a medida");

        // O cancelado, o de outro paciente e o que não existe não entram na comparação nem no registro.
        (await Medidas(a).RegistrarComparacaoAsync(c.Paciente, cancelado.Valor!.Id)).Should().BeFalse();
        (await Medidas(a).RegistrarComparacaoAsync(Guid.NewGuid(), comMedidas.Valor.Id)).Should().BeFalse();
        (await Medidas(a).RegistrarComparacaoAsync(c.Paciente, Guid.NewGuid())).Should().BeFalse();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == cancelado.Valor!.Id)).Should().Be(0, "o que não foi entregue não foi lido");
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == comMedidas.Valor.Id)).Should().Be(1);

        // Outro paciente não enxerga as medidas desta.
        (await Medidas(a).AnterioresAsync(Guid.NewGuid())).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task V111_com_o_recurso_desligado_o_motor_nao_guarda_nem_devolve_medidas_e_nada_e_registrado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var medida = MedidaDe(NoduloDoTeste, "8 mm");
        var ligado = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Nódulo medindo 8 mm.", Medidas: [medida]));
        ligado.Valor!.Medidas.Should().ContainSingle();

        var desligado = new SemMedidasNoLaudo();
        var atos = new ServicoDosDocumentos(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, desligado);
        var laudo = await atos.EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Nódulo medindo 8 mm.", Medidas: [medida]));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        laudo.Valor!.Texto.Should().Be("Nódulo medindo 8 mm.", "o laudo é o de antes: sai com o texto");
        (await a.Banco().Set<DocumentoClinico>().AsNoTracking().SingleAsync(d => d.Id == laudo.Valor.Id)).Medidas.Should().BeNull("recurso desligado: o motor ignora as medidas");

        var medidas = new MedidasDosLaudos(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, desligado);
        (await medidas.AnterioresAsync(c.Paciente)).Should().BeEmpty("recurso desligado: nada a comparar, mesmo havendo laudo com medidas");
        (await medidas.RegistrarComparacaoAsync(c.Paciente, ligado.Valor.Id)).Should().BeFalse();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == ligado.Valor.Id)).Should().Be(0);
        (await Medidas(a).AnterioresAsync(c.Paciente)).Should().ContainSingle("ligado de novo, o laudo guardado antes volta a comparar");
    }
}

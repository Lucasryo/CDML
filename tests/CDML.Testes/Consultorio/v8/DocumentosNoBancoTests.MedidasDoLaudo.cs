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
/// (coluna JSON anulável) e voltam na leitura; os laudos anteriores com medidas só chegam a quem lê o prontuário, e cada leitura
/// entra em "Quem leu o prontuário" sem o conteúdo clínico.
/// </summary>
public partial class DocumentosNoBancoTests
{
    private static MedidasDosLaudos Medidas(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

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
        const string texto = "Lobo direito medindo 4,2 × 1,8 × 1,5 cm, com volume estimado de 5,9 cm³.";

        var laudo = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, "Ultrassonografia da tireoide", texto, Medidas: medidas));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        laudo.Valor!.Texto.Should().Be(texto, "a folha leva só o texto que o médico inseriu; as medidas não viram tabela");
        laudo.Valor.Medidas.Should().BeEquivalentTo(medidas, o => o.WithStrictOrdering());

        var gravado = await a.Banco().Set<DocumentoClinico>().AsNoTracking().SingleAsync(d => d.Id == laudo.Valor.Id);
        MedidasGuardadas.DoJson(gravado.Medidas).Should().BeEquivalentTo(medidas, o => o.WithStrictOrdering(), "o banco guarda os eixos em mm e a unidade em que o médico escreveu");
        var relido = (await Leituras(a).DocumentoAsync(laudo.Valor.Id))!;
        relido.Medidas![0].Volume.Should().Be(5.9m);

        var semMedidas = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Laudo livre."));
        (await a.Banco().Set<DocumentoClinico>().AsNoTracking().SingleAsync(d => d.Id == semMedidas.Valor!.Id)).Medidas.Should().BeNull("sem medida, a coluna fica nula");
        var encaminhamento = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente,
            new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Texto: "Avaliação.", Especialidade: "Endocrinologia", Medidas: medidas));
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

        // Quem não lê o prontuário não recebe nada, e nada é registrado como lido.
        Recepcao(c);
        (await Medidas(a).AnterioresAsync(c.Paciente)).Should().BeEmpty("a recepção não lê o prontuário");
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == comMedidas.Valor!.Id)).Should().Be(0);

        // O colega lê o prontuário (a mesma regra do documento): recebe as medidas, e a leitura dele fica em "Quem leu o prontuário".
        Colega(c);
        var anteriores = await Medidas(a).AnterioresAsync(c.Paciente);
        anteriores.Should().ContainSingle("o laudo sem medidas e o cancelado ficam de fora");
        (anteriores[0].DocumentoId, anteriores[0].Data).Should().Be((comMedidas.Valor!.Id, Hoje));
        FrasesDoLaudo.Comparar(MedidaDe(NoduloDoTeste, "11 mm"), anteriores)!.Linha.Should().Be("Nódulo: 8 mm em 11/2026 → 11 mm hoje (+3 mm, +38%)");

        var leitura = await a.Banco().Set<LeituraDoProntuario>().AsNoTracking().SingleAsync(l => l.ReferenciaId == comMedidas.Valor.Id);
        (leitura.PacienteId, leitura.Onde, leitura.UsuarioId).Should().Be((c.Paciente, OndeFoiLido.Documento, (Guid?)c.OutroUsuario));
        leitura.Detalhe.Should().Be($"Laudo {comMedidas.Valor.Codigo}: medidas para comparar", "o registro diz qual documento, nunca a medida");
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == cancelado.Valor!.Id)).Should().Be(0, "o que não foi entregue não foi lido");

        // Outro paciente não enxerga as medidas desta.
        (await Medidas(a).AnterioresAsync(Guid.NewGuid())).Should().BeEmpty();
    }
}

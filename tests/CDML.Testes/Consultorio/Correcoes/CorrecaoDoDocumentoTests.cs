using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using FluentAssertions;
using Xunit;

namespace CDML.Testes.Consultorio;

/// <summary>v119, o botão "Corrigir": a regra da substituição no domínio e o escopo da correção (dados fictícios).</summary>
public class CorrecaoDoDocumentoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 13, 0, 0, TimeSpan.Zero);
    private static readonly Autor Dra = new(Guid.NewGuid(), "Dra. Ana Exemplo");
    private static readonly Guid Paciente = Guid.NewGuid();

    private static DocumentoNaCentralDeDocumentos Doc(int sequencia, TipoNaCentral tipo = TipoNaCentral.Laudo, Guid? paciente = null) =>
        DocumentoNaCentralDeDocumentos.Registrar(tipo, Guid.NewGuid(), null, paciente ?? Paciente, 2026, sequencia, $"COD{sequencia}", "Laudo",
            "Texto fictício.", "Dra. Ana Exemplo", Dra, Agora);

    [Fact]
    public void Substituir_cancela_o_antigo_com_o_motivo_e_liga_os_dois()
    {
        var antigo = Doc(1);
        var novo = Doc(2);

        antigo.SubstituirPor(novo, "Medida trocada", Dra, Agora);

        (antigo.Situacao, antigo.SubstituidoPorId, novo.CorrigeId, novo.Situacao)
            .Should().Be((SituacaoNaCentral.Cancelado, (Guid?)novo.Id, (Guid?)antigo.Id, SituacaoNaCentral.Valido));
        antigo.MotivoDoCancelamento.Should().Be($"Corrigido: substituído pelo nº {novo.Numero}. Medida trocada");
    }

    [Fact]
    public void Motivo_da_correcao_sem_motivo_extra_e_cortado_no_maximo()
    {
        DocumentoNaCentralDeDocumentos.MotivoDaCorrecao("2026/000002", "   ").Should().Be("Corrigido: substituído pelo nº 2026/000002.");
        DocumentoNaCentralDeDocumentos.MotivoDaCorrecao("2026/000002", new string('x', 500)).Length
            .Should().Be(DocumentoNaCentralDeDocumentos.MotivoMaximo);
    }

    [Fact]
    public void Substituir_recusa_a_si_mesmo_outro_paciente_outro_tipo_e_o_ja_cancelado()
    {
        var antigo = Doc(1);
        FluentActions.Invoking(() => antigo.SubstituirPor(antigo, null, Dra, Agora)).Should().Throw<RegraVioladaException>();
        FluentActions.Invoking(() => antigo.SubstituirPor(Doc(2, paciente: Guid.NewGuid()), null, Dra, Agora)).Should().Throw<RegraVioladaException>();
        FluentActions.Invoking(() => antigo.SubstituirPor(Doc(3, TipoNaCentral.Atestado), null, Dra, Agora)).Should().Throw<RegraVioladaException>();
        antigo.Situacao.Should().Be(SituacaoNaCentral.Valido, "a recusa não cancela nada");

        antigo.SubstituirPor(Doc(4), null, Dra, Agora);
        FluentActions.Invoking(() => antigo.SubstituirPor(Doc(5), null, Dra, Agora)).Should().Throw<RegraVioladaException>()
            .WithMessage("*já foi cancelado*");
    }

    [Fact]
    public async Task O_escopo_vale_so_dentro_do_using_e_segue_o_fluxo_assincrono()
    {
        var antigo = Guid.NewGuid();
        CorrecaoDoDocumento.EmCurso.Should().BeNull();
        using (CorrecaoDoDocumento.Abrir(antigo, "  troca de medida  "))
        {
            await Task.Yield();
            CorrecaoDoDocumento.EmCurso.Should().Be(new CorrecaoDoDocumento.Pedido(antigo, "troca de medida"));
            using (CorrecaoDoDocumento.Abrir(Guid.NewGuid(), " "))
            {
                CorrecaoDoDocumento.EmCurso!.Motivo.Should().BeNull();
            }

            CorrecaoDoDocumento.EmCurso!.AntigoId.Should().Be(antigo, "fechar o de dentro devolve o de fora");
        }

        CorrecaoDoDocumento.EmCurso.Should().BeNull();
        FluentActions.Invoking(() => CorrecaoDoDocumento.Abrir(Guid.Empty, null)).Should().Throw<ArgumentException>();
    }
}

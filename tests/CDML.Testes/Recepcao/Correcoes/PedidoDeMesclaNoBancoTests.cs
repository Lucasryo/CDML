using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v118 (M7, "errei, e agora?"): a recepção acha o mesmo paciente cadastrado duas vezes e não pode mesclar (permissão do gerente).
/// Agora ela PEDE a mescla: o pedido fica no cadastro, com quem, quando e por quê, e vira linha do "Precisa de você" de quem
/// mescla; a mescla feita tira o pedido da fila. PostgreSQL de verdade, dados fictícios.
/// </summary>
public class PedidoDeMesclaNoBancoTests
{
    private static readonly string[] DaRecepcao = [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar];

    private static readonly string[] DoGerente = [.. DaRecepcao, PermissoesDaRecepcao.MesclarPacientes];

    private static DadosDoPaciente Ficha(string nome) =>
        new(nome, null, new DateOnly(1961, 5, 20), null, SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null);

    private static async Task<(AmbienteComBanco A, Guid Fica, Guid Sai)> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var pacientes = a.Servico<IServicoDePacientes>();
        var fica = (await pacientes.CadastrarAsync(Ficha("Rosa Exemplo Lima"))).Valor;
        var sai = (await pacientes.PreCadastrarAsync(new DadosDoPreCadastro("Rosa E. Lima", new DateOnly(1961, 5, 20), "(11) 95555-0003"))).Valor;
        return (a, fica, sai);
    }

    private static Task<IReadOnlyList<Pendencia>> PendenciasAsync(AmbienteComBanco a) => a.Servico<IPendenciasDaGestao>().ListarAsync(false);

    [FatoComBanco]
    public async Task A_recepcao_pede_a_mescla_o_gerente_ve_no_precisa_de_voce_e_a_mescla_tira_o_pedido()
    {
        var (a, fica, sai) = await CenarioAsync();
        await using var _ = a;
        var mescla = a.Servico<IServicoDeMescla>();

        (await mescla.PedirAsync(fica, sai, "  ")).Campo.Should().Be("motivo", "sem o porquê, o gerente não tem o que conferir");
        (await mescla.PedirAsync(fica, fica, "o mesmo")).Sucesso.Should().BeFalse("o mesmo cadastro não se mescla com ele");
        var r = await mescla.PedirAsync(fica, sai, "Cadastrada no pré-cadastro e de novo no balcão");
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var ficha = (await a.Servico<IServicoDePacientes>().ObterAsync(fica))!;
        var pedido = ficha.PedidoDeMescla.Should().NotBeNull().And.Subject.As<PedidoDeMesclaNaFicha>();
        (pedido.DuplicadoId, pedido.Duplicado, pedido.Por, pedido.Motivo).Should().Be((sai, "Rosa E. Lima", "Joana Recepção", "Cadastrada no pré-cadastro e de novo no balcão"));
        (await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao == "recepcao.mescla-pedida").Select(x => x.UsuarioNome).SingleAsync()).Should().Be("Joana Recepção");
        (await a.Banco().Set<Contraparte>().SingleAsync(x => x.Id == sai)).Ativa.Should().BeTrue("o pedido não passa nada de um cadastro ao outro");
        (await PendenciasAsync(a)).Should().NotContain(p => p.Tipo == TiposDePendencia.MesclasPedidas, "a recepção não mescla: a linha é de quem mescla");

        a.Usuario.Entrar("Marta Gerente", DoGerente);
        var linha = (await PendenciasAsync(a)).Should().ContainSingle(p => p.Tipo == TiposDePendencia.MesclasPedidas).Subject;
        (linha.Quantidade, linha.ReferenciaId, linha.Acao).Should().Be((1, (Guid?)fica, "Conferir"));

        (await mescla.MesclarAsync(fica, sai, pedido.Motivo)).Sucesso.Should().BeTrue();
        (await PendenciasAsync(a)).Should().NotContain(p => p.Tipo == TiposDePendencia.MesclasPedidas, "mesclado, o pedido sai da fila");
        (await a.Servico<IServicoDePacientes>().ObterAsync(fica))!.PedidoDeMescla.Should().BeNull();
    }

    [FatoComBanco]
    public async Task Quem_so_ve_nao_pede_e_o_ja_mesclado_nao_se_pede_de_novo()
    {
        var (a, fica, sai) = await CenarioAsync();
        await using var _ = a;
        var mescla = a.Servico<IServicoDeMescla>();

        a.Usuario.Entrar("Leitora Exemplo", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
        (await mescla.PedirAsync(fica, sai, "duplicado")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);

        a.Usuario.Entrar("Marta Gerente", DoGerente);
        (await mescla.MesclarAsync(fica, sai, "Cadastrada duas vezes")).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        (await mescla.PedirAsync(fica, sai, "duplicado")).Mensagem.Should().Contain("já foi mesclado");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "recepcao.mescla-pedida")).Should().Be(0, "a recusa não deixa trilha");
    }
}

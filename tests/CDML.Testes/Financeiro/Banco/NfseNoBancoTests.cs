using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Nfse;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// NFS-e do particular num PostgreSQL de verdade (dados fictícios): sem configuração não prepara; cada recebimento de paciente
/// vira uma nota "a emitir" uma vez só, com o ISS; o estornado não; emitir pede número e código; cancelar pede motivo.
/// </summary>
public class NfseNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task Prepara_uma_nota_por_recebimento_de_paciente_com_iss_registra_a_emissao_e_cancela_com_motivo()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco · conta movimento");
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente]);
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Nota", null, new DateOnly(1988, 1, 9),
            RecepcaoNoBancoTests.Cpf("518237467"), SexoDoPaciente.Feminino, "(11) 90000-0007", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var semCpf = await a.ContraparteAsync("Paciente Exemplo Sem CPF");
        var laboratorio = await a.ContraparteAsync("Laboratório Exemplo", TipoDeContraparte.Fornecedor);
        var categoria = await a.CategoriaAsync("1.01");

        async Task<Guid> ReceberAsync(Guid quem, decimal valor, string descricao)
        {
            var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, quem, descricao, null, categoria, Hoje, [new ParcelaInformada(valor, Hoje)]));
            var b = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, Hoje, valor));
            b.Sucesso.Should().BeTrue(b.Mensagem);
            return b.Valor;
        }

        await ReceberAsync(paciente, 350m, "Consulta particular");
        await ReceberAsync(semCpf, 180m, "Retorno particular");
        var estornado = await ReceberAsync(paciente, 90m, "Sessão avulsa");
        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(estornado, "Lançado em dobro")).Sucesso.Should().BeTrue();
        await ReceberAsync(laboratorio, 500m, "Reembolso de exame");   // não é paciente: não entra

        var nfse = a.Servico<IServicoDaNfse>();
        (await nfse.PrepararAsync(Hoje, Hoje)).Mensagem.Should().Contain("Configure a NFS-e", "sem configuração não há nota");
        (await nfse.ConfigurarAsync("4.1", null, 2m, "Consulta médica")).Sucesso.Should().BeFalse("o item é como 4.01");
        (await nfse.ConfigurarAsync("4.01", null, 6m, "Consulta médica")).Sucesso.Should().BeFalse("o ISS vai até 5%");
        (await nfse.ConfigurarAsync("4.01", "040101", 2m, "Serviço médico: {atendimento}")).Sucesso.Should().BeTrue();

        (await nfse.PrepararAsync(Hoje, Hoje)).Valor.Should().Be(2);
        (await nfse.PrepararAsync(Hoje, Hoje)).Valor.Should().Be(0, "preparar de novo não duplica");

        var lista = await nfse.ListarAsync(Hoje, Hoje);
        (lista.AEmitir, lista.ValorAEmitir, lista.SemCpf).Should().Be((2, 530m, 1));
        var nota = lista.Notas.Single(n => n.Tomador == "Paciente Exemplo Nota");
        (nota.Iss, nota.Discriminacao, nota.CpfDoTomador).Should().Be((7.00m, "Serviço médico: Consulta particular", RecepcaoNoBancoTests.Cpf("518237467")));

        (await nfse.RegistrarEmissaoAsync(nota.Id, "12A", "ABCD-1234")).Sucesso.Should().BeFalse("número só de algarismos");
        (await nfse.RegistrarEmissaoAsync(nota.Id, "1234", "ABCD-1234")).Sucesso.Should().BeTrue();
        (await nfse.RegistrarEmissaoAsync(nota.Id, "1235", "ABCD-1235")).Sucesso.Should().BeFalse("já emitida");
        lista = await nfse.ListarAsync(Hoje, Hoje);
        (lista.Emitidas, lista.ValorEmitido, lista.IssEmitido).Should().Be((1, 350m, 7.00m));

        var outra = lista.Notas.Single(n => n.Situacao == SituacaoDaNfse.AEmitir);
        (await nfse.CancelarAsync(outra.Id, "")).Sucesso.Should().BeFalse("cancelar pede motivo");
        (await nfse.CancelarAsync(outra.Id, "Paciente pediu nota no nome da empresa")).Sucesso.Should().BeTrue();
        (await nfse.ListarAsync(Hoje, Hoje)).Notas.Single(n => n.Id == outra.Id).Situacao.Should().Be(SituacaoDaNfse.Cancelada);

        a.Usuario.Entrar("Só Vê", [PermissoesDoFinanceiro.Ver]);
        (await a.Servico<IServicoDaNfse>().ConfigurarAsync("4.01", null, 3m, "Consulta médica")).Sucesso.Should().BeFalse("configurar é da gerência");
    }

    [FatoComBanco]
    public async Task Pagamento_dividido_em_duas_formas_vira_uma_nota_so_com_a_soma()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco · conta movimento");
        var paciente = await a.ContraparteAsync("Paciente Exemplo Dividido");
        var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta particular", null, await a.CategoriaAsync("1.01"), Hoje, [new ParcelaInformada(350m, Hoje)]));
        // Dinheiro 250 + PIX 100: dois movimentos do mesmo título no mesmo dia (B27).
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, Hoje, 250m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, Hoje, 100m))).Sucesso.Should().BeTrue();

        var nfse = a.Servico<IServicoDaNfse>();
        (await nfse.ConfigurarAsync("4.01", "040101", 2m, "Serviço médico: {atendimento}")).Sucesso.Should().BeTrue();
        (await nfse.PrepararAsync(Hoje, Hoje)).Valor.Should().Be(1, "um pagamento, uma nota");
        (await nfse.PrepararAsync(Hoje, Hoje)).Valor.Should().Be(0, "o segundo movimento do grupo já tem nota");
        (await nfse.ListarAsync(Hoje, Hoje)).Notas.Should().ContainSingle().Which.Valor.Should().Be(350m);
    }
}

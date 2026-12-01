using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// F4 (teste de uso do Master, 01/12/2026): o cadastro não guardava a escolha "Profissional sem acesso ao sistema", e o selo da Equipe e o
/// "Ainda falta" continuavam cobrando acesso de quem foi cadastrado assim de propósito. Num PostgreSQL de verdade, dados fictícios.
/// </summary>
public class ProfissionalSemAcessoDePropositoNoBancoTests
{
    [FatoComBanco]
    public async Task Sem_acesso_de_proposito_nao_cobra_acesso_e_o_cadastro_antigo_continua_cobrando()
    {
        var (a, _) = await ProfissionalCompletoNoBancoTests.AmbienteAsync();
        await using var _a = a;
        var completo = a.Servico<IServicoDoProfissionalCompleto>();

        var r = await completo.SalvarAsync(new DadosDoProfissionalCompleto(null, ProfissionalCompletoNoBancoTests.Quem("900201"), SemAcessoDeProposito: true));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var id = r.Valor!.ProfissionalId;
        r.Valor.Falta.Should().Be(FaltaNoProfissional.Preco | FaltaNoProfissional.Repasse, "o \"Ainda falta\" não cobra o acesso de quem não usa o sistema");
        (await completo.FaltasAsync())[id].Should().NotHaveFlag(FaltaNoProfissional.Acesso, "a lista da Equipe lê o mesmo campo");
        (await a.Banco().Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == id)).SemAcessoDeProposito.Should().BeTrue();

        // Controle: o cadastro que já existia (ninguém escolheu) continua "Sem acesso" no selo.
        var antigo = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(ProfissionalCompletoNoBancoTests.Quem("900202"))).Valor;
        (await completo.FaltasAsync())[antigo].Should().HaveFlag(FaltaNoProfissional.Acesso);
    }

    [FatoComBanco]
    public async Task Editar_sem_mexer_no_acesso_guarda_a_escolha_e_dar_acesso_a_desfaz()
    {
        var (a, perfil) = await ProfissionalCompletoNoBancoTests.AmbienteAsync();
        await using var _a = a;
        var completo = a.Servico<IServicoDoProfissionalCompleto>();
        var id = (await completo.SalvarAsync(new DadosDoProfissionalCompleto(null, ProfissionalCompletoNoBancoTests.Quem("900203"), SemAcessoDeProposito: true))).Valor!.ProfissionalId;

        // A edição de outro passo manda SemAcessoDeProposito = false (padrão): não apaga a escolha.
        (await completo.SalvarAsync(new DadosDoProfissionalCompleto(id, ProfissionalCompletoNoBancoTests.Quem("900203") with { Cbo = "251505" }))).Sucesso.Should().BeTrue();
        (await completo.FaltasAsync())[id].Should().NotHaveFlag(FaltaNoProfissional.Acesso);

        // Dar acesso desfaz a escolha (agora ele entra no sistema).
        var comAcesso = await completo.SalvarAsync(new DadosDoProfissionalCompleto(id, ProfissionalCompletoNoBancoTests.Quem("900203") with { Cbo = "251505" },
            Acesso: new AcessoInformado(ComoDarAcesso.CriarAgora, "psic.sem.acesso@exemplo.com.br", perfil)));
        comAcesso.Sucesso.Should().BeTrue(comAcesso.Mensagem);
        (await a.Banco().Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == id)).SemAcessoDeProposito.Should().BeFalse();
    }
}

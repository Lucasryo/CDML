using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Rodada v88, o passo "Valores e repasse" do cadastro do profissional, num PostgreSQL de verdade com dados fictícios: lê o que vale
/// hoje (Tabela do particular e regra padrão), grava vigência nova sem apagar a velha, "usar este" não grava nada, erro não deixa
/// nada pela metade e, dentro da transação do "Cadastrar", a recusa desfaz o profissional também. Hoje é quinta, 12/11/2026.
/// </summary>
public class ValoresDoProfissionalNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private const string Especialidade = "Clínica geral";

    private static async Task<AmbienteComBanco> AmbienteAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.EspecialidadesDoCatalogoAsync();
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFinanceiro.ConfigurarRepasses,
            PermissoesDoFaturamento.Configurar]);
        var r = await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(
            new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta · Clínica geral", 300m, new DateOnly(2026, 1, 1), Especialidade));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return a;
    }

    private static async Task<Guid> ProfissionalAsync(AmbienteComBanco a, string nome, string numero, string? especialidade = Especialidade)
    {
        var r = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional(nome, "CRM", numero, "SP", "225125", especialidade));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    [FatoComBanco]
    public async Task Le_o_de_hoje_grava_vigencia_nova_e_o_preco_velho_fica_no_historico()
    {
        await using var a = await AmbienteAsync();

        // O guia "Novo": ainda sem profissional, o passo mostra o preço de todos ("usar este") e nenhum repasse. v95: sem especialidade.
        (await a.Servico<IGravacaoDosValoresDoProfissional>().LerAsync(null, Especialidade)).Should().Be(new ValoresDoProfissional(300m, null, null, null));

        var prof = await ProfissionalAsync(a, "Dra. Exemplo Valores", "654330");
        var gravado = await a.Servico<IGravacaoDosValoresDoProfissional>().GravarAsync(prof, Especialidade, new ValoresDoProfissional(350m, 150m, TipoDeRepasse.Percentual, 50m));
        gravado.Sucesso.Should().BeTrue(gravado.Mensagem);
        (await a.Servico<IGravacaoDosValoresDoProfissional>().LerAsync(prof, Especialidade)).Should().Be(new ValoresDoProfissional(350m, 150m, TipoDeRepasse.Percentual, 50m));

        // v95: o preço do cadastro do profissional é a exceção DELE; o de todos (300) continua valendo para os outros.
        var consultas = await a.Banco().Set<PrecoDoParticular>().Where(p => p.Tipo == TipoDeAgendamento.Consulta).OrderBy(p => p.VigenteDe).ToListAsync();
        consultas.Select(p => (p.Valor, p.Especialidade, p.ProfissionalId, p.VigenteDe, p.VigenteAte)).Should().Equal(
            (300m, (string?)null, (Guid?)null, new DateOnly(2026, 1, 1), (DateOnly?)null),
            (350m, (string?)null, (Guid?)prof, Hoje, (DateOnly?)null));
        var regra = await a.Banco().Set<RegraDeRepasse>().SingleAsync(r => r.ProfissionalId == prof);
        (regra.Origem, regra.Base, regra.Tipo, regra.Valor, regra.VigenteDe, regra.CodigoDoProcedimento, regra.TipoDeAtendimentoId)
            .Should().Be((OrigemDaRegra.Particular, BaseDoRepasse.Recebido, TipoDeRepasse.Percentual, 50m, Hoje, (string?)null, (Guid?)null));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "particular.preco-incluido" || r.Acao == "repasse.regra.incluida")).Should().Be(4, "3 preços (1 da semente) e 1 regra");

        // "Usar este" (nulo) e o mesmo valor de hoje não gravam nada.
        var precosAntes = await a.Banco().Set<PrecoDoParticular>().CountAsync();
        (await a.Servico<IGravacaoDosValoresDoProfissional>().GravarAsync(prof, Especialidade, new ValoresDoProfissional(null, 150m, TipoDeRepasse.Percentual, 50m))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<PrecoDoParticular>().CountAsync()).Should().Be(precosAntes);
        (await a.Banco().Set<RegraDeRepasse>().CountAsync()).Should().Be(1);

        // Mudar de novo no mesmo dia: o preço de hoje não se sobrepõe (o novo vale amanhã); a regra de hoje "nunca valeu" e a nova entra.
        (await a.Servico<IGravacaoDosValoresDoProfissional>().GravarAsync(prof, Especialidade, new ValoresDoProfissional(380m, null, TipoDeRepasse.ValorFixo, 40m))).Sucesso.Should().BeTrue();
        (await a.Servico<IGravacaoDosValoresDoProfissional>().LerAsync(prof, Especialidade)).Should().Be(new ValoresDoProfissional(350m, 150m, TipoDeRepasse.ValorFixo, 40m));
        a.Relogio.Hoje = Hoje.AddDays(1);
        (await a.Servico<IGravacaoDosValoresDoProfissional>().LerAsync(prof, Especialidade)).PrecoDaConsulta.Should().Be(380m);
        var regras = await a.Banco().Set<RegraDeRepasse>().Where(r => r.ProfissionalId == prof).ToListAsync();
        regras = [.. regras.OrderByDescending(r => r.VigenteAte is not null)];
        regras.Select(r => (r.Tipo, r.Valor, r.VigenteDe, r.VigenteAte)).Should().Equal(
            (TipoDeRepasse.Percentual, 50m, Hoje, (DateOnly?)Hoje.AddDays(-1)),
            (TipoDeRepasse.ValorFixo, 40m, Hoje, (DateOnly?)null));
    }

    [FatoComBanco]
    public async Task Erro_em_um_campo_nao_grava_nada_e_sem_preco_e_sem_repasse_leem_nulo()
    {
        await using var a = await AmbienteAsync();
        var prof = await ProfissionalAsync(a, "Dr. Exemplo Sem Valores", "654331", especialidade: null);

        // v95: sem exceção própria, vale o preço de todos (300); sem regra, "Sem repasse".
        (await a.Servico<IGravacaoDosValoresDoProfissional>().LerAsync(prof, null)).Should().Be(new ValoresDoProfissional(300m, null, null, null));

        var precos = await a.Banco().Set<PrecoDoParticular>().CountAsync();
        foreach (var (valores, campo) in new[]
                 {
                     (new ValoresDoProfissional(200m, null, TipoDeRepasse.Percentual, 120m), GravacaoDosValoresDoProfissional.CampoDoValor),
                     (new ValoresDoProfissional(200m, null, TipoDeRepasse.ValorFixo, null), GravacaoDosValoresDoProfissional.CampoDoValor),
                     (new ValoresDoProfissional(200m, null, null, 30m), GravacaoDosValoresDoProfissional.CampoDoTipo),
                     (new ValoresDoProfissional(200m, -1m, null, null), GravacaoDosValoresDoProfissional.CampoDoRetorno),
                     (new ValoresDoProfissional(200.555m, null, null, null), GravacaoDosValoresDoProfissional.CampoDaConsulta),
                 })
        {
            var r = await a.Servico<IGravacaoDosValoresDoProfissional>().GravarAsync(prof, null, valores);
            r.Sucesso.Should().BeFalse();
            r.Campo.Should().Be(campo, r.Mensagem);
        }

        (await a.Banco().Set<PrecoDoParticular>().CountAsync()).Should().Be(precos, "o preço válido da consulta não entrou sozinho");
        (await a.Banco().Set<RegraDeRepasse>().CountAsync()).Should().Be(0);

        // Sem especialidade, o preço vai só para este profissional; e "Pular" (tudo nulo) não pede permissão nem grava.
        (await a.Servico<IGravacaoDosValoresDoProfissional>().GravarAsync(prof, null, new ValoresDoProfissional(200m, null, null, null))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<PrecoDoParticular>().SingleAsync(p => p.ProfissionalId == prof)).Especialidade.Should().BeNull();
        a.Usuario.Entrar("Ana Recepção", [PermissoesDaRecepcao.Ver]);
        (await a.Servico<IGravacaoDosValoresDoProfissional>().GravarAsync(prof, null, new ValoresDoProfissional(null, null, null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IGravacaoDosValoresDoProfissional>().LerAsync(prof, null)).Should().Be(new ValoresDoProfissional(null, null, null, null), "a recepção não vê valor");
        var semPermissao = await a.Servico<IGravacaoDosValoresDoProfissional>().GravarAsync(prof, null, new ValoresDoProfissional(250m, null, null, null));
        (semPermissao.Sucesso, semPermissao.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao));
    }

    [FatoComBanco]
    public async Task Dentro_da_transacao_do_cadastrar_a_recusa_desfaz_o_profissional_e_o_aceite_grava_tudo()
    {
        await using var a = await AmbienteAsync();

        // Como a Clínica faz no "Cadastrar": uma transação no banco do escopo, o profissional, depois os valores.
        async Task<bool> CadastrarAsync(string nome, string numero, ValoresDoProfissional valores)
        {
            using var escopo = a.Escopos.CreateScope();
            var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
            await using var transacao = await banco.Database.BeginTransactionAsync();
            var prof = await escopo.ServiceProvider.GetRequiredService<IServicoDeCadastrosDoFaturamento>()
                .CriarProfissionalAsync(new DadosDoProfissional(nome, "CRM", numero, "SP", "225125", Especialidade));
            prof.Sucesso.Should().BeTrue(prof.Mensagem);
            var r = await escopo.ServiceProvider.GetRequiredService<IGravacaoDosValoresDoProfissional>().GravarAsync(prof.Valor, Especialidade, valores);
            if (!r.Sucesso)
            {
                await transacao.RollbackAsync();
                return false;
            }

            await transacao.CommitAsync();
            return true;
        }

        (await CadastrarAsync("Dr. Exemplo Recusado", "654332", new ValoresDoProfissional(320m, null, TipoDeRepasse.Percentual, 150m))).Should().BeFalse();
        (await a.Banco().Set<ProfissionalDaClinica>().AnyAsync(p => p.Nome == "Dr. Exemplo Recusado")).Should().BeFalse("nada fica pela metade");
        (await a.Banco().Set<PrecoDoParticular>().CountAsync()).Should().Be(1);

        (await CadastrarAsync("Dra. Exemplo Aceita", "654333", new ValoresDoProfissional(320m, 160m, TipoDeRepasse.ValorFixo, 60m))).Should().BeTrue();
        var id = await a.Banco().Set<ProfissionalDaClinica>().Where(p => p.Nome == "Dra. Exemplo Aceita").Select(p => p.Id).SingleAsync();
        (await a.Servico<IGravacaoDosValoresDoProfissional>().LerAsync(id, Especialidade)).Should().Be(new ValoresDoProfissional(320m, 160m, TipoDeRepasse.ValorFixo, 60m));
    }
}

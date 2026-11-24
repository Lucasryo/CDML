using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Implantacao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CDML.Testes.Implantacao;

/// <summary>
/// O histórico clínico fictício (teste de uso de 24/11/2026): numa base semeada, o semear-clinico cria consultas passadas de
/// convênio atendidas pelo serviço do consultório (evolução, parte com receita, atestado e exame, finalizadas pelo profissional
/// do horário) e não roda duas vezes sem --forcar. Dados fictícios.
/// </summary>
public class SemeadorClinicoTests
{
    [Fact]
    public async Task Sem_a_palavra_de_confirmacao_recusa()
    {
        var erro = new StringWriter();
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Clinica"] = "Host=localhost;Database=nao_usado" }).Build();
        (await ComandosDoSemeador.SemearClinicoAsync(configuracao, [], TextWriter.Null, erro)).Should().Be(2);
        erro.ToString().Should().Contain("--confirmar FICTICIO");
    }

    [FatoComBanco]
    public async Task Cria_atendimentos_passados_finalizados_com_documentos_e_nao_roda_duas_vezes()
    {
        await using var a = await AmbienteComBanco.CriarAsync(DateOnly.FromDateTime(DateTime.Today));
        var pasta = Directory.CreateTempSubdirectory("cdml-semclin-").FullName;
        try
        {
            var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Clinica"] = a.Banco().Database.GetConnectionString(),
                ["Arquivos:Pasta"] = pasta,
                ["Financeiro:TarefasLigadas"] = "false",
                ["Cobranca:TarefaLigada"] = "false",
            }).Build();
            var saida = new StringWriter();
            (await ComandosDoSemeador.SemearAsync(configuracao, ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], saida, saida)).Should().Be(0, saida.ToString());
            var banco = a.Banco();
            // O médico de teste: um usuário fictício ligado à primeira profissional (como o bot do consultório na homologação).
            var perfil = new CDML.Dominio.Acesso.Perfil("Profissional teste", false, CDML.Dominio.Acesso.PerfilDePartida.Profissional, []);
            var medico = new CDML.Dominio.Acesso.Usuario("Médica Fictícia de Teste", "medica@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
            banco.Add(perfil);
            banco.Add(medico);
            await banco.SaveChangesAsync();
            var agenda = await banco.Set<AgendaDoProfissional>().OrderBy(g => g.Id).FirstAsync();
            agenda.Definir(agenda.DuracaoEmMinutos, agenda.Turnos.ToList(), agenda.ProcedimentoDaConsulta, medico.Id, new CDML.Dominio.Financeiro.Autor(null, "Teste"), DateTimeOffset.UtcNow);
            await banco.SaveChangesAsync();
            banco.ChangeTracker.Clear();
            var antes = await banco.Set<AtendimentoClinico>().CountAsync();

            (await ComandosDoSemeador.SemearClinicoAsync(configuracao, ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], saida, saida)).Should().Be(0, saida.ToString());
            banco.ChangeTracker.Clear();
            var novos = await banco.Set<AtendimentoClinico>().Where(x => x.Situacao == SituacaoDoAtendimentoClinico.Finalizado && x.Evolucao != null).ToListAsync();
            (novos.Count - antes).Should().BeGreaterThanOrEqualTo(6, saida.ToString());
            novos.Should().OnlyContain(x => x.ImportadoDe == null, "é atendimento do próprio CDML, não importado");
            var hoje = DateOnly.FromDateTime(DateTime.Today);
            (await banco.Set<Agendamento>().Where(x => x.Observacao == SemeadorClinico.Marca).ToListAsync())
                .Should().OnlyContain(x => x.Data < hoje && x.Situacao == SituacaoDoAgendamento.Atendido && x.ConvenioId != null);
            (await banco.Set<Prescricao>().CountAsync()).Should().BeGreaterThan(0, saida.ToString());
            (await banco.Set<Atestado>().CountAsync()).Should().BeGreaterThan(0, saida.ToString());
            (await banco.Set<PedidoDeExame>().CountAsync()).Should().BeGreaterThan(0, saida.ToString());
            novos.Should().OnlyContain(x => x.ProfissionalId == agenda.Id, "só o profissional com usuário ligado atende");
            saida.ToString().Should().Contain("sem usuário ligado");

            (await ComandosDoSemeador.SemearClinicoAsync(configuracao, ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], saida, saida)).Should().Be(3);
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }
}

using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recursos;

/// <summary>
/// v111 num PostgreSQL de verdade (dados fictícios): a dependência vale pela mesma decisão do serviço (na hora, sem reiniciar), o
/// "Para quem" conta com ela, o histórico geral traz as mudanças de todos os recursos com o nome (nunca a chave), e a rotina de
/// fundo pergunta pelo ambiente.
/// </summary>
public class RecursosV111NoBancoTests
{
    [FatoComBanco]
    public async Task Desligar_o_portal_desliga_os_dependentes_na_hora_o_historico_conta_e_a_rotina_de_fundo_respeita()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 3));
        var banco = a.Banco();
        var recepcao = new Perfil("Recepção", false, PerfilDePartida.Recepcao, []);
        banco.Add(recepcao);
        var joana = new Usuario("Joana Exemplo", "joana@clinica.exemplo", recepcao.Id, "hash", a.Relogio.Agora, a.Relogio.Agora);
        banco.Add(joana);
        await banco.SaveChangesAsync();
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoAcesso.ConfigurarRecursos]);
        var recursos = a.Servico<IServicoDeRecursos>();
        var admin = a.Servico<IAdministracaoDeRecursos>();
        const string portal = CatalogoDeRecursos.PortalDoPaciente;
        const string marcar = CatalogoDeRecursos.MarcarPeloPortal;

        (await admin.HistoricoAsync()).Should().BeEmpty("nada mudou ainda");
        (await recursos.EstaLigadoParaAsync(marcar, joana.Id)).Should().BeTrue();
        (await recursos.EstaLigadoParaAsync(marcar, null)).Should().BeTrue("o paciente do portal: só o ambiente e o padrão");

        (await admin.MudarAsync(new MudancaPedida(portal, EscopoDoRecurso.Ambiente, "Production", false, "Portal em manutenção"))).Sucesso.Should().BeTrue();
        (await recursos.EstaLigadoParaAsync(marcar, joana.Id)).Should().BeFalse("o portal desligado desliga marcar pelo portal, na hora");
        (await recursos.EstaLigadoParaAsync(marcar, null)).Should().BeFalse();
        (await recursos.EstaLigadoParaAsync(CatalogoDeRecursos.Agenda, joana.Id)).Should().BeTrue("o que não depende do portal segue");
        var linha = (await admin.ListarAsync()).Single(r => r.Chave == marcar);
        linha.LigadoAqui.Should().BeTrue("a regra dele não mudou");
        linha.LigadoPara.Should().Be(0, "mas ninguém usa: o \"Para quem\" conta a dependência");
        (await admin.DetalheAsync(marcar))!.Recurso.LigadoPara.Should().Be(0, "o detalhe diz o mesmo que a lista");
        (await admin.DetalheAsync(marcar))!.Ambientes.Single(e => e.Atual).Ligado.Should().BeNull("a regra do portal não aparece como regra de marcar");

        // A rotina de fundo (sem ninguém na tela) pergunta pelo ambiente.
        await using (var escopo = a.Escopos.CreateAsyncScope())
        {
            (await RecursoNoMotor.LigadoNoAmbienteAsync(escopo.ServiceProvider, marcar, default)).Should().BeFalse("desligado para o ambiente: a rotina não age");
            (await RecursoNoMotor.LigadoNoAmbienteAsync(escopo.ServiceProvider, CatalogoDeRecursos.ReguaDeCobranca, default)).Should().BeTrue("ligado: a rotina age");
        }

        // Prova negativa: ligar o portal de volta religa (a regra sai, volta o padrão).
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(5);
        (await admin.MudarAsync(new MudancaPedida(portal, EscopoDoRecurso.Ambiente, "Production", null, null))).Sucesso.Should().BeTrue();
        (await recursos.EstaLigadoParaAsync(marcar, joana.Id)).Should().BeTrue();
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(5);
        (await admin.MudarAsync(new MudancaPedida(CatalogoDeRecursos.Dmed, EscopoDoRecurso.Perfil, recepcao.Id.ToString(), false, null))).Sucesso.Should().BeTrue();

        var historico = await admin.HistoricoAsync();
        historico.Select(h => (h.Recurso, h.AlvoNome, h.De, h.Para, h.Motivo)).Should().Equal(
            ("DMED", "Perfil Recepção", null, false, null),
            ("Portal do paciente", "Produção", false, null, null),
            ("Portal do paciente", "Produção", null, false, "Portal em manutenção"));
        historico.Should().OnlyContain(h => h.Por == "Renata Gestora");
        historico.Should().NotContain(h => h.Recurso.Contains("portal-do-paciente", StringComparison.Ordinal), "o nome, nunca a chave");
        (await admin.HistoricoAsync(1)).Should().ContainSingle().Which.Recurso.Should().Be("DMED", "o limite corta as mais antigas");

        // Só o Master lê o histórico.
        a.Usuario.Entrar("Joana Exemplo", UsuarioFalso.TodasAsPermissoes);
        var semPermissao = () => admin.HistoricoAsync();
        await semPermissao.Should().ThrowAsync<Exception>("a permissão de configurar recursos é só do Master");
    }
}

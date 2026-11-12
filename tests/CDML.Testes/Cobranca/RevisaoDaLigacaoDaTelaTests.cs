using CDML.Aplicacao.Cobranca;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using FluentAssertions;
using static CDML.Testes.Cobranca.Fabrica;
using R = CDML.Dominio.Cobranca;

namespace CDML.Testes.Cobranca;

/// <summary>Revisão da régua sobre a ligação da tela (ReguaSobreOServico): o que a tela não mostra não se perde.</summary>
public sealed class RevisaoDaLigacaoDaTelaTests
{
    private static (Cenario C, ReguaSobreOServico Tela) Montar()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        return (c, new ReguaSobreOServico(c.Consultas, c.Configuracao, c.Acoes));
    }

    [Fact]
    public async Task Editar_etapa_de_email_nao_apaga_o_texto_curto_do_whatsapp_de_reserva()
    {
        var (c, tela) = Montar();
        var etapa = (await tela.ConfiguracaoAsync()).Etapas.First(e => e.Canal == CanalDeCobranca.Email);
        var curtoAntes = (await c.Configuracao.ObterAsync()).Etapas.Single(e => e.Id == etapa.Id).TextoCurto;

        (await tela.SalvarEtapaAsync(new(etapa.Id, etapa.Nome, etapa.Dias, CanalDeCobranca.Email, etapa.Assunto, "Olá, {primeiro_nome}. Texto novo do e-mail.")))
            .Ok.Should().BeTrue();

        var depois = (await c.Configuracao.ObterAsync()).Etapas.Single(e => e.Id == etapa.Id);
        depois.Texto.Should().Be("Olá, {primeiro_nome}. Texto novo do e-mail.");
        depois.TextoCurto.Should().Be(curtoAntes);
    }

    [Fact]
    public async Task Etapa_de_whatsapp_mostra_e_edita_o_texto_curto_e_salva_sem_assunto()
    {
        var (c, tela) = Montar();
        var etapa = (await tela.ConfiguracaoAsync()).Etapas.First(e => e.Canal == CanalDeCobranca.TarefaDeWhatsApp);
        var visao = (await c.Configuracao.ObterAsync()).Etapas.Single(e => e.Id == etapa.Id);
        etapa.Texto.Should().Be(visao.TextoCurto, "a tela de uma etapa de WhatsApp mostra o texto que vai no WhatsApp");

        var r = await tela.SalvarEtapaAsync(new(etapa.Id, etapa.Nome, etapa.Dias, CanalDeCobranca.TarefaDeWhatsApp, null, "Olá, {primeiro_nome}. Consta {valor}."));

        r.Ok.Should().BeTrue(r.Mensagem);
        var depois = (await c.Configuracao.ObterAsync()).Etapas.Single(e => e.Id == etapa.Id);
        depois.TextoCurto.Should().Be("Olá, {primeiro_nome}. Consta {valor}.");
        depois.Texto.Should().Be(visao.Texto, "o e-mail de reserva continua o mesmo");
        depois.Assunto.Should().Be(visao.Assunto);
    }

    [Fact]
    public async Task Nova_etapa_de_whatsapp_sem_assunto_salva_com_o_assunto_padrao()
    {
        var (c, tela) = Montar();

        var r = await tela.SalvarEtapaAsync(new(null, "Último contato", 45, CanalDeCobranca.TarefaDeWhatsApp, null, "Olá, {primeiro_nome}. Seguimos com {valor} em aberto."));

        r.Ok.Should().BeTrue(r.Mensagem);
        (await c.Configuracao.ObterAsync()).Etapas.Single(e => e.Dias == 45).Assunto.Should().Be(ReguaSobreOServico.AssuntoPadrao);
    }

    [Fact]
    public async Task Dia_repetido_volta_no_campo_dias()
    {
        var (_, tela) = Montar();

        var r = await tela.SalvarEtapaAsync(new(null, "Duplicada", 5, CanalDeCobranca.Email, "Assunto", "Olá, {primeiro_nome}."));

        r.Ok.Should().BeFalse();
        r.Erro("Dias").Should().Contain("Já existe uma etapa neste dia");
    }

    [Fact]
    public async Task Previa_e_mensagem_ao_paciente_sempre_terminam_com_parar()
    {
        var (_, tela) = Montar();

        var previa = await tela.PreviaAsync(new(null, "Teste", 7, CanalDeCobranca.Email, "Assunto", "Olá, {primeiro_nome}. Consta {valor}."));

        previa.Texto.Should().Contain(MontadorDeEnvios.LinhaParar);
    }

    [Fact]
    public async Task Historico_vem_no_horario_de_brasilia()
    {
        var (c, tela) = Montar();
        c.Titulos.Parcelas.Add(Parcela(D(11)));
        await c.LigarReguaAsync();
        c.Relogio.Agora = new DateTimeOffset(2027, 3, 8, 13, 0, 0, TimeSpan.Zero); // 10h em Brasília, como o banco devolve (UTC)
        await c.Executor.ExecutarCicloAsync();

        var h = await tela.HistoricoAsync(Ana);

        h!.Envios.Single().Quando.Offset.Should().Be(TimeSpan.FromHours(-3));
        h.Envios.Single().Quando.Hour.Should().Be(10);
    }

    [Fact]
    public void Mensagem_montada_leva_parar_mesmo_se_o_modelo_tirou()
    {
        var montador = new MontadorDeEnvios(new PixFalso());
        var regua = R.ReguaPadrao.Criar();
        var etapa = regua.AlterarEtapa(regua.Etapas[0].Id, "Lembrete", -3, R.CanalDeCobranca.Email, new R.ModeloDeMensagem("Oi", "Olá, {primeiro_nome}.", "Olá, {primeiro_nome}."));
        var parcela = Parcela(D(11));
        var planejado = new R.EnvioPlanejado(Ana, parcela.NomeDoDevedor, R.OrigemDoTitulo.Particular, R.CanalDeCobranca.Email, etapa, parcela.Email, null, null,
            [new R.ItemPlanejado(parcela, etapa.Id, 0)]);

        var envio = montador.Montar(planejado, new ClinicaFalsa().Dados, D(8), DateTimeOffset.UtcNow, "Teste");

        envio.Texto.Should().Contain(MontadorDeEnvios.LinhaParar);
        envio.Html.Should().Contain("responda PARAR");
        envio.TextoCurto.Should().EndWith(")");
        envio.TextoCurto.Should().Contain("PARAR");
    }
}

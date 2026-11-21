using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cobranca;
using FluentAssertions;
using static CDML.Testes.Cobranca.Fabrica;

namespace CDML.Testes.Cobranca;

/// <summary>A rodada da régua com e-mail falso nos quatro estados, WhatsApp e avisos. Segunda, 08/03/2027, 10h.</summary>
public class ExecucaoDaReguaTests
{
    private static async Task<Cenario> CenarioLigadoAsync(params ParcelaParaCobranca[] parcelas)
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        c.Titulos.Parcelas.AddRange(parcelas);
        await c.LigarReguaAsync();
        return c;
    }

    [Fact]
    public async Task Rodada_grava_o_envio_e_entrega_o_email_com_chave_estavel()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11), 350m));

        var resumo = await c.Executor.ExecutarCicloAsync();

        resumo.EnviosCriados.Should().Be(1);
        resumo.EmailsEntregues.Should().Be(1);
        var envio = c.Memoria.Envios.Single();
        envio.Situacao.Should().Be(SituacaoDoEnvio.Enviado);
        envio.Tentativas.Should().ContainSingle().Which.Desfecho.Should().Be(DesfechoDaTentativa.Sucesso);
        var email = c.Email.Enviadas.Single();
        email.Para.Should().Be("ana@exemplo.invalid");
        email.ChaveDeIdempotencia.Should().Be($"cobranca-{envio.Id:N}");
        email.CorpoTexto.Should().Contain("Olá, Ana.").And.Contain("R$ 350,00").And.Contain("11/03/2027").And.Contain("PIXFALSO|350.00|COB");
        email.CorpoTexto.Should().NotContain("Pacote fictício", "descrição interna pode revelar dado de saúde");
        email.CorpoHtml.Should().Contain("<p");
    }

    [Fact]
    public async Task Rodar_varias_vezes_no_mesmo_dia_nao_repete_nada()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));

        await c.Executor.ExecutarCicloAsync();
        c.Relogio.IrPara(2027, 3, 8, 15);
        var segunda = await c.Executor.ExecutarCicloAsync();

        segunda.EnviosCriados.Should().Be(0);
        c.Email.Enviadas.Should().ContainSingle();
    }

    [Fact]
    public async Task Planejamento_e_trilha_gravam_no_mesmo_salvamento()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        c.Email.Configurado = false;
        var antes = c.Memoria.Salvamentos;

        await c.Executor.PlanejarEGravarAsync((await c.Repositorio.ObterReguaAsync())!, D(8));

        c.Memoria.Salvamentos.Should().Be(antes + 1);
        c.Memoria.Envios.Should().ContainSingle();
        c.Memoria.Trilha.Should().Contain(t => t.Acao == "Régua planejou o dia" && t.UsuarioNome == "Régua automática");
    }

    [Fact]
    public async Task Email_nao_configurado_fica_registrado_e_reenvia_quando_ligar()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        c.Email.Configurado = false;

        var resumo = await c.Executor.ExecutarCicloAsync();

        resumo.EmailsNaoConfigurados.Should().Be(1);
        var envio = c.Memoria.Envios.Single();
        envio.Situacao.Should().Be(SituacaoDoEnvio.NaoConfigurado);
        (await c.Consultas.EmailsComProblemaAsync()).NaoConfigurados.Should().Be(1);
        (await c.Acoes.ReenviarNaoConfiguradosAsync()).Ok.Should().BeFalse("o e-mail ainda não está ligado");

        c.Email.Configurado = true;
        (await c.Acoes.ReenviarNaoConfiguradosAsync()).Ok.Should().BeTrue();
        await c.Executor.ExecutarCicloAsync();

        envio.Situacao.Should().Be(SituacaoDoEnvio.Enviado);
        c.Email.Enviadas.Single().ChaveDeIdempotencia.Should().Be($"cobranca-{envio.Id:N}");
    }

    [Fact]
    public async Task Recusado_fica_visivel_e_nao_reenvia_sozinho()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        c.Email.Resposta = DesfechoExterno.Recusado;

        await c.Executor.ExecutarCicloAsync();
        c.Relogio.IrPara(2027, 3, 8, 16);
        await c.Executor.ExecutarCicloAsync();

        c.Email.Enviadas.Should().ContainSingle();
        c.Memoria.Envios.Single().Situacao.Should().Be(SituacaoDoEnvio.Recusado);
        (await c.Consultas.EmailsComProblemaAsync()).Recusados.Should().ContainSingle();
    }

    [Fact]
    public async Task Sem_resposta_vira_nao_se_sabe_e_so_reenvia_por_decisao_da_equipe_com_a_mesma_chave()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        c.Email.Explodir = true;

        var resumo = await c.Executor.ExecutarCicloAsync();
        resumo.EmailsSemConfirmacao.Should().Be(1);
        c.Email.Explodir = false;
        await c.Executor.ExecutarCicloAsync();

        var envio = c.Memoria.Envios.Single();
        envio.Situacao.Should().Be(SituacaoDoEnvio.NaoSeSabe);
        c.Email.Enviadas.Should().BeEmpty("não se sabe nunca é repetido sozinho");

        var resultado = await c.Acoes.ReenviarEmailAsync(envio.Id);

        resultado.Ok.Should().BeTrue(resultado.Mensagem);
        c.Email.Enviadas.Single().ChaveDeIdempotencia.Should().Be($"cobranca-{envio.Id:N}", "se o primeiro saiu, o provedor não duplica");
        c.Memoria.Trilha.Should().Contain(t => t.Acao == "E-mail reenviado" && t.UsuarioNome == "Pessoa Fictícia da Equipe");
    }

    [Fact]
    public async Task Resposta_nao_se_sabe_do_provedor_tambem_nao_reenvia()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        c.Email.Resposta = DesfechoExterno.NaoSeSabe;

        await c.Executor.ExecutarCicloAsync();
        await c.Executor.ExecutarCicloAsync();

        c.Email.Enviadas.Should().ContainSingle();
        c.Memoria.Envios.Single().Situacao.Should().Be(SituacaoDoEnvio.NaoSeSabe);
    }

    [Fact]
    public async Task Entrega_interrompida_vira_sem_confirmacao_depois_do_prazo()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        c.Email.Configurado = false;
        await c.Executor.PlanejarEGravarAsync((await c.Repositorio.ObterReguaAsync())!, D(8));
        var envio = c.Memoria.Envios.Single();
        envio.IniciarTentativa(c.Relogio.Agora); // o sistema "caiu" aqui

        c.Relogio.Agora = c.Relogio.Agora.AddMinutes(20);
        (await c.Executor.RecuperarInterrompidosAsync()).Should().Be(1);

        envio.Situacao.Should().Be(SituacaoDoEnvio.NaoSeSabe);
        envio.Tentativas.Single().Mensagem.Should().Contain("Confira com o paciente");
    }

    [Fact]
    public async Task Pago_antes_da_entrega_cancela_e_nao_manda()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        await c.Executor.PlanejarEGravarAsync((await c.Repositorio.ObterReguaAsync())!, D(8));
        c.Titulos.Pagar(c.Titulos.Parcelas[0].ParcelaId, D(8));

        await c.Executor.ExecutarCicloAsync();

        c.Email.Enviadas.Should().BeEmpty();
        var envio = c.Memoria.Envios.Single();
        envio.Situacao.Should().Be(SituacaoDoEnvio.Cancelado);
        envio.Observacao.Should().Contain("paga antes do envio");
    }

    [Fact]
    public async Task Pagar_cancela_a_tarefa_de_whatsapp_pendente()
    {
        var c = await CenarioLigadoAsync(Parcela(D(3))); // +5 → hoje, WhatsApp
        await c.Executor.ExecutarCicloAsync();
        var tarefa = c.Memoria.Envios.Single();
        tarefa.Situacao.Should().Be(SituacaoDoEnvio.AguardandoEquipe);

        c.Titulos.Pagar(c.Titulos.Parcelas[0].ParcelaId, D(8));
        (await c.Executor.ParcelasMudaramDeSituacaoAsync([c.Titulos.Parcelas[0].ParcelaId])).Should().Be(1);

        tarefa.Situacao.Should().Be(SituacaoDoEnvio.Cancelado);
        (await c.Consultas.TarefasDeWhatsAppPendentesAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Tarefa_de_whatsapp_traz_o_link_pronto_e_a_equipe_marca()
    {
        var c = await CenarioLigadoAsync(Parcela(D(3), 120m));
        await c.Executor.ExecutarCicloAsync();

        var tarefa = (await c.Consultas.TarefasDeWhatsAppPendentesAsync()).Single();
        tarefa.Link.Should().StartWith("https://wa.me/5500900000001?text=Ol%C3%A1%2C%20Ana.");
        var link = tarefa.Link!;
        Uri.UnescapeDataString(link[(link.IndexOf("text=", StringComparison.Ordinal) + 5)..]).Should().Be(tarefa.Mensagem);
        tarefa.Mensagem.Should().Contain("R$ 120,00").And.Contain("PARAR");
        c.Email.Enviadas.Should().BeEmpty("WhatsApp não tem API: quem manda é a equipe");

        (await c.Acoes.MarcarWhatsAppNaoConseguiuAsync(tarefa.EnvioId, " ")).Ok.Should().BeFalse("precisa dizer o motivo");
        (await c.Acoes.MarcarWhatsAppEnviadoAsync(tarefa.EnvioId, null)).Ok.Should().BeTrue();
        (await c.Acoes.MarcarWhatsAppEnviadoAsync(tarefa.EnvioId, null)).Ok.Should().BeFalse("duplo clique não marca duas vezes");

        var envio = c.Memoria.Envios.Single();
        envio.Situacao.Should().Be(SituacaoDoEnvio.FeitoPelaEquipe);
        envio.ConcluidoPorNome.Should().Be("Pessoa Fictícia da Equipe");
    }

    [Fact]
    public async Task Opt_out_vira_aviso_no_painel_e_a_equipe_resolve()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        (await c.Acoes.RegistrarRecusaDeContatoAsync(Ana, "Pediu por telefone")).Ok.Should().BeTrue();

        await c.Executor.ExecutarCicloAsync();

        c.Email.Enviadas.Should().BeEmpty();
        var aviso = (await c.Consultas.AvisosAbertosAsync()).Single();
        aviso.Texto.Should().Contain("Tarefa manual").And.Contain("pediu para não receber");
        (await c.Acoes.ResolverAvisoAsync(aviso.EnvioId, "Liguei; paga sexta")).Ok.Should().BeTrue();
        (await c.Consultas.AvisosAbertosAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Promessa_registrada_pausa_cancela_o_pendente_e_avisa_quando_vence()
    {
        var c = await CenarioLigadoAsync(Parcela(D(3)));
        await c.Executor.ExecutarCicloAsync(); // tarefa de WhatsApp de +5

        var resultado = await c.Acoes.RegistrarPromessaAsync(Ana, D(10), "Paga na quarta");

        resultado.Ok.Should().BeTrue();
        c.Memoria.Envios.Single().Situacao.Should().Be(SituacaoDoEnvio.Cancelado);
        c.Memoria.Trilha.Should().Contain(t => t.Acao == "Promessa de pagamento" && t.UsuarioId == c.Usuario.Id);

        c.Relogio.IrPara(2027, 3, 9);
        (await c.Executor.ExecutarCicloAsync()).EnviosCriados.Should().Be(0);

        c.Relogio.IrPara(2027, 3, 11);
        await c.Executor.ExecutarCicloAsync();
        (await c.Consultas.AvisosAbertosAsync()).Should().ContainSingle().Which.Titulo.Should().StartWith("Promessa vencida");

        c.Relogio.IrPara(2027, 3, 12);
        await c.Executor.ExecutarCicloAsync();
        (await c.Consultas.AvisosAbertosAsync()).Should().ContainSingle("o aviso de promessa vencida sai uma vez só");
    }

    [Fact]
    public async Task Fora_do_horario_ou_em_dia_nao_util_nao_planeja_nem_entrega()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));

        c.Relogio.IrPara(2027, 3, 8, 7);
        (await c.Executor.ExecutarCicloAsync()).PorQueNaoPlanejou.Should().Be("Fora do horário de envio.");
        c.Relogio.IrPara(2027, 3, 6, 10);
        (await c.Executor.ExecutarCicloAsync()).PorQueNaoPlanejou.Should().Be("Hoje não é dia útil.");

        c.Memoria.Envios.Should().BeEmpty();
    }

    [Fact]
    public async Task Regua_criada_na_primeira_leitura_nasce_desligada_e_nao_envia()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        c.Titulos.Parcelas.Add(Parcela(D(11)));

        var resumo = await c.Executor.ExecutarCicloAsync();

        resumo.PorQueNaoPlanejou.Should().Be("A régua está desligada.");
        c.Memoria.Regua.Should().NotBeNull();
        c.Memoria.Trilha.Should().Contain(t => t.Acao == "Régua padrão criada");
    }

    [Fact]
    public async Task Sem_permissao_nada_muda_e_a_frase_diz_a_quem_pedir()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        var semPermissao = new ConfiguracaoDaRegua(c.Repositorio, c.Clinica, c.Email, new UsuarioFalso(), c.Relogio);
        var acoesSem = new AcoesDaEquipe(c.Repositorio, c.Titulos, c.Clinica, c.Montador, c.Executor, c.Email, c.Calendario, new UsuarioFalso(), c.Relogio);

        var r1 = await semPermissao.LigarAsync(true);
        var r2 = await acoesSem.RegistrarPromessaAsync(Ana, D(10), null);
        var r3 = await acoesSem.EnviarAgoraAsync(Ana, ReguaPadrao.Criar().Etapas[0].Id);

        new[] { r1, r2, r3 }.Should().OnlyContain(r => !r.Ok && r.Mensagem.Contains("gestor"));
        (await c.Repositorio.ObterReguaAsync())?.Ligada.Should().NotBe(true);
        c.Memoria.Pausas.Should().BeEmpty();
    }

    [Fact]
    public async Task Gestor_configura_etapa_com_trilha_e_validacao()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        var dados = new DadosDaEtapa("Último lembrete", 45, CanalDeCobranca.Email, "Assunto", "Olá {primeiro_nome}, {valor}.", "Olá {primeiro_nome}");

        (await c.Configuracao.AdicionarEtapaAsync(dados)).Ok.Should().BeTrue();
        (await c.Configuracao.AdicionarEtapaAsync(dados with { Dias = 60, Texto = "{desconhecida}" })).Mensagem.Should().Contain("{desconhecida}");
        (await c.Configuracao.DefinirHorarioAsync(new TimeOnly(8, 30), new TimeOnly(17, 0))).Ok.Should().BeTrue();
        (await c.Configuracao.DefinirLimitesAsync(2, 6)).Mensagem.Should().Contain("1 a 5");
        (await c.Configuracao.DefinirLimitesAsync(2, 1)).Ok.Should().BeTrue();

        var visao = await c.Configuracao.ObterAsync();
        visao.Etapas.Should().HaveCount(7);
        visao.InicioDoEnvio.Should().Be(new TimeOnly(8, 30));
        visao.MaximoPorSemana.Should().Be(1);
        visao.Pendencias.Should().BeEmpty();
        visao.EmailConfigurado.Should().BeTrue();
        c.Memoria.Trilha.Select(t => t.Acao).Should().Contain(["Etapa criada", "Horário da régua alterado", "Limites da régua alterados"]);
    }

    [Fact]
    public async Task Previa_usa_dados_ficticios_e_mostra_erros_e_avisos()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));

        var previa = await c.Configuracao.PreviaAsync(new DadosDaEtapa("x", 1, CanalDeCobranca.Email, "Oi {primeiro_nome}", "Valor {valor}. Vai para o Serasa. {erro}", "Curto"));

        previa.Assunto.Should().Be("Oi Ana");
        previa.Texto.Should().Contain("R$ 700,00");
        previa.Erros.Should().ContainSingle().Which.Should().Contain("{erro}");
        previa.AvisosDeTom.Should().ContainSingle();
    }

    [Fact]
    public async Task Envio_manual_respeita_limite_diario_pausa_e_autorizacao()
    {
        var c = await CenarioLigadoAsync(Parcela(D(1), 90m), Parcela(D(2), 90m, Bruno, "Bruno Fictício", email: null, autorizaWhatsApp: false));
        var etapaEmail = c.Memoria.Regua!.Etapas.Single(e => e.DiasEmRelacaoAoVencimento == 12).Id;

        var r = await c.Acoes.EnviarAgoraAsync(Ana, etapaEmail);
        r.Ok.Should().BeTrue(r.Mensagem);
        c.Email.Enviadas.Should().ContainSingle().Which.CorpoTexto.Should().Contain("R$ 90,00");
        c.Memoria.Envios.Single().Manual.Should().BeTrue();

        (await c.Acoes.EnviarAgoraAsync(Ana, etapaEmail)).Mensagem.Should().Contain("Já recebeu uma mensagem hoje");
        (await c.Acoes.EnviarAgoraAsync(Bruno, etapaEmail)).Mensagem.Should().Contain("Sem canal autorizado");
    }

    [Fact]
    public async Task Convenio_vira_aviso_para_o_faturamento_sem_falar_com_ninguem()
    {
        var c = await CenarioLigadoAsync(Parcela(D(3), 900m, ConvenioX, "Convênio Fictício", origem: OrigemDoTitulo.Convenio));

        await c.Executor.ExecutarCicloAsync();

        c.Email.Enviadas.Should().BeEmpty();
        var aviso = (await c.Consultas.AvisosAbertosAsync()).Single();
        aviso.Origem.Should().Be(OrigemDoTitulo.Convenio);
        aviso.Texto.Should().Contain("canal da operadora");
    }

    [Fact]
    public async Task Toda_mensagem_ao_paciente_leva_razao_social_cnpj_e_endereco()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)), Parcela(D(3), devedor: Bruno, nome: "Bruno Fictício"));

        await c.Executor.ExecutarCicloAsync();

        var email = c.Email.Enviadas.Single();
        // A identificação (CDC art. 42-A) fecha o corpo; o rodapé da moldura vem depois do "--".
        email.CorpoTexto[..email.CorpoTexto.LastIndexOf("\n--\n", StringComparison.Ordinal)].TrimEnd().Should().EndWith("Clínica Exemplo Fictícia Ltda · CNPJ 00.000.000/0000-00 · Rua Fictícia, 100, Cidade Exemplo");
        email.CorpoHtml.Should().Contain("CNPJ 00.000.000/0000-00");
        var tarefa = (await c.Consultas.TarefasDeWhatsAppPendentesAsync()).Single();
        tarefa.Mensagem.Should().Contain("CNPJ 00.000.000/0000-00");
        Uri.UnescapeDataString(tarefa.Link!).Should().Contain("CNPJ 00.000.000/0000-00");
    }

    [Fact]
    public async Task Sem_identificacao_da_clinica_nenhuma_mensagem_sai_e_a_equipe_e_avisada()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        c.Clinica.Dados = c.Clinica.Dados with { Cnpj = null, Endereco = " " };

        await c.Executor.ExecutarCicloAsync();

        c.Email.Enviadas.Should().BeEmpty();
        var aviso = (await c.Consultas.AvisosAbertosAsync()).Single();
        aviso.Texto.Should().Contain("falta CNPJ, endereço").And.Contain("art. 42-A");
        (await c.Configuracao.ObterAsync()).Pendencias.Should().Contain(p => p.Contains("CNPJ"));
    }

    [Fact]
    public async Task Contestacao_pausa_a_regua_ate_a_analise()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));

        (await c.Acoes.RegistrarContestacaoAsync(Ana, D(15), "Diz que o valor está errado")).Ok.Should().BeTrue();
        await c.Executor.ExecutarCicloAsync();

        c.Memoria.Envios.Should().BeEmpty();
        var fora = (await c.Consultas.ProximosEnviosAsync()).ForaDaRegua;
        fora.Should().Contain(f => f.Motivo.Contains("contestou"));
        c.Memoria.Trilha.Should().Contain(t => t.Acao == "Contestação do paciente");
    }

    [Fact]
    public async Task Envio_manual_respeita_o_limite_semanal()
    {
        var c = await CenarioLigadoAsync(Parcela(D(1), 90m));
        var etapa = c.Memoria.Regua!.Etapas.Single(e => e.DiasEmRelacaoAoVencimento == 12).Id;
        (await c.Configuracao.DefinirLimitesAsync(3, 1)).Ok.Should().BeTrue();
        c.Relogio.IrPara(2027, 3, 4);
        (await c.Acoes.EnviarAgoraAsync(Ana, etapa)).Ok.Should().BeTrue();

        c.Relogio.IrPara(2027, 3, 8);
        (await c.Acoes.EnviarAgoraAsync(Ana, etapa)).Mensagem.Should().Contain("últimos 7 dias");
    }

    [Fact]
    public async Task Reenvio_sem_confirmacao_para_endereco_novo_usa_chave_nova()
    {
        var c = await CenarioLigadoAsync(Parcela(D(11)));
        c.Email.Explodir = true;
        await c.Executor.ExecutarCicloAsync();
        var envio = c.Memoria.Envios.Single();
        c.Email.Explodir = false;
        c.Titulos.Parcelas[0] = c.Titulos.Parcelas[0] with { Email = "ana.nova@exemplo.invalid" };

        (await c.Acoes.ReenviarEmailAsync(envio.Id)).Ok.Should().BeTrue();

        var enviado = c.Email.Enviadas.Single();
        enviado.Para.Should().Be("ana.nova@exemplo.invalid");
        enviado.ChaveDeIdempotencia.Should().NotBe($"cobranca-{envio.Id:N}", "mesma chave com outro corpo o provedor recusa (409)");
    }
}

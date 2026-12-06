using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Aplicacao.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Portal;

/// <summary>
/// Orçamento aceito pelo paciente no portal, num PostgreSQL de verdade (dados fictícios; quinta, 12/11/2026). A Ana tem acesso ao
/// portal; a Bruna, não. O token só existe na resposta do envio; o banco guarda o hash. O paciente vê o que foi congelado no envio.
/// </summary>
public class OrcamentoNoPortalNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private sealed record Cenario(AmbienteComBanco A, Guid Ana, Guid Bruna, Guid PrecoId);

    private static DadosDoPaciente Paciente(string nome, string cpf) =>
        new(nome, null, new DateOnly(1982, 4, 2), cpf, SexoDoPaciente.Feminino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        // Orçamentos nasce desligado: a clínica destes testes o ligou.
        var b = a.Banco();
        b.Add(RegraDeRecurso.Criar(CatalogoDeRecursos.Orcamentos, EscopoDoRecurso.Ambiente, "Production", true, CDML.Dominio.Financeiro.Autor.Sistema, a.Relogio.Agora));
        await b.SaveChangesAsync();
        a.Usuario.Entrar("Joana Recepção", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar]);
        var preco = await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 180m, new DateOnly(2026, 1, 1)));
        preco.Sucesso.Should().BeTrue(preco.Mensagem);
        var pacientes = a.Servico<IServicoDePacientes>();
        var ana = (await pacientes.CadastrarAsync(Paciente("Ana Fictícia Orçamento", RecepcaoNoBancoTests.Cpf("314159262")))).Valor;
        var bruna = (await pacientes.CadastrarAsync(Paciente("Bruna Fictícia Orçamento", RecepcaoNoBancoTests.Cpf("271828182")))).Valor;
        var acesso = await a.Servico<IServicoDeAcessoDoPaciente>().GerarAsync(ana);
        acesso.Sucesso.Should().BeTrue(acesso.Mensagem);
        return new Cenario(a, ana, bruna, preco.Valor);
    }

    private static async Task<Guid> OrcamentoAsync(Cenario c, Guid paciente, int validadeEmDias = 5, decimal desconto = 0m)
    {
        var r = await c.A.Servico<IServicoDaRecepcaoV8A>().CriarOrcamentoAsync(new NovoOrcamento(paciente, null, null,
            [new ItemInformado(c.PrecoId, "Consulta", 1, 180m), new ItemInformado(null, "Eletrocardiograma", 2, 60.25m)], desconto, Hoje.AddDays(validadeEmDias), "Pagamento na recepção ou por PIX"));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    private static Task<List<string>> TrilhaAsync(AmbienteComBanco a, Guid orcamento, string acao) =>
        a.Banco().Set<RegistroDeAuditoria>().Where(x => x.EntidadeId == orcamento && x.Acao == acao).Select(x => x.Resumo).ToListAsync();

    [FatoComBanco]
    public async Task Gerar_o_link_abrir_aceitar_duas_vezes_e_o_valor_fica_congelado_no_envio()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana, desconto: 10m);

        var envio = await servico.EnviarAsync(orcamento);
        envio.Sucesso.Should().BeTrue(envio.Mensagem);
        var link = envio.Valor!;
        link.Caminho.Should().Be($"/portal/orcamento/{link.Token}").And.NotContain("Ana").And.NotContain(c.Ana.ToString());
        var gravado = await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync();
        gravado.HashDoToken.Should().Be(EnvioDoOrcamento.Hash(link.Token)).And.NotBe(link.Token, "o token não vai ao banco");
        (gravado.Total, gravado.ValidoAte).Should().Be((290.50m, Hoje.AddDays(5)));
        (await TrilhaAsync(a, orcamento, "recepcao.orcamento-enviado-ao-portal")).Should().ContainSingle().Which.Should().Contain("R$ 290,50");

        // A Bruna não tem acesso ao portal: o envio é recusado e nada é gravado.
        var daBruna = await OrcamentoAsync(c, c.Bruna);
        var semPortal = await servico.EnviarAsync(daBruna);
        (semPortal.Sucesso, semPortal.Mensagem).Should().Be((false, ServicoDoOrcamentoNoPortal.FraseSemPortal));
        (await a.Banco().Set<EnvioDoOrcamento>().CountAsync()).Should().Be(1);

        // O preço da consulta sobe depois do envio: o que a paciente vê não muda.
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 250m, Hoje.AddDays(1))))
            .Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje.AddDays(1);

        (await servico.AbrirAsync(c.Bruna, link.Token)).Should().BeNull("o link de outro paciente responde como se não existisse");
        (await servico.AbrirAsync(c.Ana, "nao-e-um-token")).Should().BeNull();
        var visto = await servico.AbrirAsync(c.Ana, link.Token);
        visto.Should().NotBeNull();
        (visto!.Situacao, visto.Total, visto.Desconto, visto.Itens[0].ValorUnitario).Should().Be((SituacaoDoOrcamentoNoPortal.PodeDecidir, 290.50m, 10m, 180m));
        visto.Texto.Should().Contain("Total: R$ 290,50");
        (await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync()).VistoEm.Should().Be(a.Relogio.Agora);
        var andamento = (await servico.AndamentosAsync()).PorOrcamento[orcamento];
        (andamento.Passo, andamento.Feitos, andamento.Pago).Should().Be((PassoDoOrcamentoNoPortal.Visto, 2, false));

        // Aceite: dois toques (ou F5) gravam uma vez só.
        a.Relogio.Hora = new TimeOnly(11, 30);
        (await servico.AceitarAsync(c.Ana, link.Token, "192.168.0.9")).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(11, 31);
        (await servico.AceitarAsync(c.Ana, link.Token, "10.0.0.1")).Sucesso.Should().BeTrue("o segundo aceite responde igual e não grava");
        var aceito = await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync();
        (aceito.AceitoEm!.Value.ToOffset(TimeSpan.FromHours(-3)).TimeOfDay, aceito.EnderecoDaDecisao).Should().Be((new TimeSpan(11, 30, 0), "192.168.0.9"));
        aceito.TextoAceito.Should().Be(aceito.TextoCongelado).And.Contain("R$ 290,50");
        EnvioDoOrcamento.Hash(aceito.TextoAceito!).Should().Be(aceito.ImpressaoDoTexto);
        (await TrilhaAsync(a, orcamento, "portal.orcamento-aceito")).Should().ContainSingle();
        (await a.Banco().Set<OrcamentoDoParticular>().AsNoTracking().SingleAsync(o => o.Id == orcamento)).Situacao.Should().Be(SituacaoDoOrcamento.Aberto);

        // O aceite vira aviso para a recepção, até o orçamento ser convertido.
        (await servico.AceitosParaResolverAsync()).Should().ContainSingle(x => x.OrcamentoId == orcamento && x.Total == 290.50m && x.Paciente == "Ana Fictícia Orçamento");
        (await servico.AndamentosAsync()).PorOrcamento[orcamento].Feitos.Should().Be(3);

        // Sem a chave PIX, o portal diz como pagar; com ela, o PIX tem o valor exato congelado. PIX gerado não é pago.
        var semChave = await servico.AbrirAsync(c.Ana, link.Token);
        (semChave!.Situacao, semChave.Pix, semChave.SemPix).Should().Be((SituacaoDoOrcamentoNoPortal.Aceito, (CDML.Aplicacao.Portas.PixGerado?)null,
            "O pagamento por PIX ainda não está ligado na clínica: pague na recepção."));
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, "financeiro@clinica-exemplo.com.br", "Clínica Exemplo", "São Paulo",
            null, null))).Sucesso.Should().BeTrue();
        var comPix = await servico.AbrirAsync(c.Ana, link.Token);
        comPix!.Pix.Should().NotBeNull();
        a.Pix.Gerados.Last().Valor.Should().Be(290.50m);
        a.Pix.Gerados.Last().Identificador.Should().StartWith("O").And.HaveLength(25);
        comPix.Pago.Should().BeFalse();
        (await servico.AndamentosAsync()).PorOrcamento[orcamento].Pago.Should().BeFalse("o PIX gerado não marca pago: a baixa é da conciliação ou do balcão");

        // Depois do aceite, a recepção não revoga nem reenvia.
        (await servico.RevogarAsync(orcamento)).Mensagem.Should().Contain("não se desfaz");
        (await servico.EnviarAsync(orcamento)).Mensagem.Should().Contain("já aceitou");
    }

    [FatoComBanco]
    public async Task Reenviar_revoga_o_link_anterior_e_o_link_revogado_nao_aceita()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana);

        var primeiro = (await servico.EnviarAsync(orcamento)).Valor!;
        var semVer = await servico.EnviarAsync(orcamento);
        (semVer.Sucesso, semVer.Mensagem).Should().Be((false, ServicoDoOrcamentoNoPortal.FraseJaHaLinkAtivo), "duas abas: sem o envio que a pessoa viu, nada é revogado");
        var segundo = (await servico.EnviarAsync(orcamento, primeiro.EnvioId)).Valor!;
        segundo.Token.Should().NotBe(primeiro.Token);
        (await servico.AbrirAsync(c.Ana, primeiro.Token))!.Situacao.Should().Be(SituacaoDoOrcamentoNoPortal.Cancelado);
        var velho = await servico.AceitarAsync(c.Ana, primeiro.Token, null);
        (velho.Sucesso, velho.Mensagem).Should().Be((false, "Este link foi cancelado pela clínica. Peça um novo à recepção."));

        (await servico.RevogarAsync(orcamento)).Sucesso.Should().BeTrue();
        (await servico.AbrirAsync(c.Ana, segundo.Token))!.Situacao.Should().Be(SituacaoDoOrcamentoNoPortal.Cancelado);
        (await servico.AceitarAsync(c.Ana, segundo.Token, null)).Sucesso.Should().BeFalse();
        (await servico.RevogarAsync(orcamento)).Mensagem.Should().Be("Este orçamento não tem link ativo no portal.");
        var andamento = (await servico.AndamentosAsync()).PorOrcamento[orcamento];
        (andamento.Revogado, andamento.LinkVale).Should().Be((true, false));
        (await a.Banco().Set<EnvioDoOrcamento>().CountAsync(e => e.AceitoEm != null)).Should().Be(0);
        (await TrilhaAsync(a, orcamento, "recepcao.orcamento-link-cancelado")).Should().ContainSingle();
    }

    [FatoComBanco]
    public async Task Recusar_com_motivo_marca_o_orcamento_recusado_e_o_motivo_nao_vai_para_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await servico.EnviarAsync(orcamento)).Valor!;

        (await servico.RecusarAsync(c.Ana, link.Token, "Achei caro, vou pensar", "192.168.0.9")).Sucesso.Should().BeTrue();
        (await servico.RecusarAsync(c.Ana, link.Token, "outro", null)).Sucesso.Should().BeTrue("a segunda recusa responde igual e não grava");
        var e = await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync();
        (e.MotivoDaRecusa, e.Passo).Should().Be(("Achei caro, vou pensar", PassoDoOrcamentoNoPortal.Recusado));
        (await a.Banco().Set<OrcamentoDoParticular>().AsNoTracking().SingleAsync(o => o.Id == orcamento)).Situacao.Should().Be(SituacaoDoOrcamento.Recusado);
        (await TrilhaAsync(a, orcamento, "portal.orcamento-recusado")).Should().ContainSingle().Which.Should().NotContain("caro", "texto livre do paciente não vai para a trilha");
        (await servico.AceitarAsync(c.Ana, link.Token, null)).Mensagem.Should().Contain("recusou");
        (await servico.AceitosParaResolverAsync()).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Orcamento_vencido_nao_pode_ser_aceito()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana, validadeEmDias: 1);
        var link = (await servico.EnviarAsync(orcamento)).Valor!;

        a.Relogio.Hoje = Hoje.AddDays(2);
        var aberto = await servico.AbrirAsync(c.Ana, link.Token);
        (aberto!.Situacao, aberto.Frase).Should().Be((SituacaoDoOrcamentoNoPortal.Vencido, "Este orçamento venceu em 13/11/2026. Peça um novo à recepção."));
        var r = await servico.AceitarAsync(c.Ana, link.Token, null);
        (r.Sucesso, r.Mensagem).Should().Be((false, "Este orçamento venceu em 13/11/2026. Peça um novo à recepção."));
        (await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync()).AceitoEm.Should().BeNull();
        (await servico.EnviarAsync(orcamento)).Mensagem.Should().Contain("venceu", "vencido também não se reenvia");
    }

    private static async Task LigarPixAsync(AmbienteComBanco a) =>
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, "financeiro@clinica-exemplo.com.br", "Clínica Exemplo",
            "São Paulo", null, null))).Sucesso.Should().BeTrue();

    [FatoComBanco]
    public async Task Aceito_e_depois_recusado_pela_clinica_vira_resolvido_na_recepcao_sem_pix()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await LigarPixAsync(a);
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await servico.EnviarAsync(orcamento)).Valor!;
        (await servico.AceitarAsync(c.Ana, link.Token, null)).Sucesso.Should().BeTrue();
        (await servico.AbrirAsync(c.Ana, link.Token))!.Pix.Should().NotBeNull("aceito e em aberto: o PIX aparece");
        var gerados = a.Pix.Gerados.Count;

        (await a.Servico<IServicoDaRecepcaoV8A>().RecusarOrcamentoAsync(orcamento)).Sucesso.Should().BeTrue();

        var depois = await servico.AbrirAsync(c.Ana, link.Token);
        (depois!.Situacao, depois.Frase, depois.Pix).Should().Be((SituacaoDoOrcamentoNoPortal.ResolvidoNaRecepcao, ServicoDoOrcamentoNoPortal.FraseResolvido,
            (CDML.Aplicacao.Portas.PixGerado?)null), "recusado pela clínica não oferece PIX");
        a.Pix.Gerados.Count.Should().Be(gerados, "nenhum PIX novo foi gerado");
    }

    [FatoComBanco]
    public async Task Aceito_e_convertido_nao_oferece_o_pix_do_orcamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await LigarPixAsync(a);
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await servico.EnviarAsync(orcamento)).Valor!;
        (await servico.AceitarAsync(c.Ana, link.Token, null)).Sucesso.Should().BeTrue();
        // Convertido (no balcão, em horário ou pacote): aqui só a situação importa.
        (await a.Banco().Database.ExecuteSqlInterpolatedAsync($"UPDATE cdml.\"OrcamentosDoParticular\" SET \"Situacao\" = 2 WHERE \"Id\" = {orcamento}")).Should().Be(1);
        var gerados = a.Pix.Gerados.Count;

        var depois = await servico.AbrirAsync(c.Ana, link.Token);
        (depois!.Situacao, depois.Pix, depois.SemPix).Should().Be((SituacaoDoOrcamentoNoPortal.Aceito, (CDML.Aplicacao.Portas.PixGerado?)null,
            ServicoDoOrcamentoNoPortal.FraseConvertido));
        a.Pix.Gerados.Count.Should().Be(gerados);
    }

    [FatoComBanco]
    public async Task Recusa_da_clinica_encerra_o_link_e_o_aceite_depois_nao_grava()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await servico.EnviarAsync(orcamento)).Valor!;

        (await a.Servico<IServicoDaRecepcaoV8A>().RecusarOrcamentoAsync(orcamento)).Sucesso.Should().BeTrue();

        var envio = await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync();
        envio.RevogadoEm.Should().NotBeNull("a recusa mexe na linha do envio: a versão segura um aceite simultâneo");
        (await TrilhaAsync(a, orcamento, "recepcao.orcamento-recusado")).Should().ContainSingle().Which.Should().Contain("link do portal foi encerrado");
        (await servico.AceitarAsync(c.Ana, link.Token, null)).Sucesso.Should().BeFalse();
        (await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync()).AceitoEm.Should().BeNull();
        (await servico.AbrirAsync(c.Ana, link.Token))!.Situacao.Should().Be(SituacaoDoOrcamentoNoPortal.ResolvidoNaRecepcao);
    }

    [FatoComBanco]
    public async Task Aceite_carregado_antes_da_recusa_da_clinica_nao_grava_por_cima()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var orcamento = await OrcamentoAsync(c, c.Ana);
        (await a.Servico<IServicoDoOrcamentoNoPortal>().EnviarAsync(orcamento)).Sucesso.Should().BeTrue();

        // O paciente leu o envio (e o orçamento em aberto) numa conexão; a recusa da recepção grava no meio; o aceite chega depois.
        await using var doPaciente = a.Banco();
        var envio = await doPaciente.Set<EnvioDoOrcamento>().SingleAsync();
        var o = await doPaciente.Set<OrcamentoDoParticular>().SingleAsync(x => x.Id == orcamento);
        (await a.Servico<IServicoDaRecepcaoV8A>().RecusarOrcamentoAsync(orcamento)).Sucesso.Should().BeTrue();
        envio.Aceitar(o, Hoje, a.Relogio.Agora, null).Should().BeTrue();
        var gravar = () => doPaciente.SaveChangesAsync();
        await gravar.Should().ThrowAsync<DbUpdateConcurrencyException>("a recusa e o aceite se enxergam pela versão do envio");
    }

    [FatoComBanco]
    public async Task Um_link_ativo_por_orcamento_mesmo_com_envios_ao_mesmo_tempo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var orcamento = await OrcamentoAsync(c, c.Ana);
        (await a.Servico<IServicoDoOrcamentoNoPortal>().EnviarAsync(orcamento)).Sucesso.Should().BeTrue();

        // O banco segura um segundo link ativo gravado por fora do serviço (o que dois envios simultâneos fariam).
        var banco = a.Banco();
        var o = await banco.Set<OrcamentoDoParticular>().SingleAsync(x => x.Id == orcamento);
        banco.Add(EnvioDoOrcamento.Enviar(o, EnvioDoOrcamento.Hash(EnvioDoOrcamento.GerarToken()), Hoje, new CDML.Dominio.Financeiro.Autor(null, "Outra aba"), a.Relogio.Agora));
        var gravar = () => banco.SaveChangesAsync();
        (await gravar.Should().ThrowAsync<DbUpdateException>()).Which.InnerException!.Message.Should().Contain("IX_portal_orcamentos_enviados_UmLinkAtivo");

        // Três envios juntos (uma "tela" por envio): no fim, um link só valendo; quem perdeu ouve uma frase que diz o que fazer.
        var servicos = Enumerable.Range(0, 3).Select(_ => a.Servico<IServicoDoOrcamentoNoPortal>()).ToList();
        var respostas = await Task.WhenAll(servicos.Select(s => Task.Run(() => s.EnviarAsync(orcamento))));
        respostas.Should().Contain(r => r.Sucesso);
        respostas.Where(r => !r.Sucesso).Select(r => r.Mensagem).Should().OnlyContain(m => m == ServicoDoOrcamentoNoPortal.FraseJaHaLinkAtivo);
        (await a.Banco().Set<EnvioDoOrcamento>().CountAsync(e => e.OrcamentoId == orcamento && e.RevogadoEm == null)).Should().Be(1);
    }

    [FatoComBanco]
    public async Task O_orcamento_mais_antigo_da_pagina_mantem_a_barra_mesmo_com_mais_de_400_envios_mais_novos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        a.Relogio.Hora = new TimeOnly(8, 0);
        var antigo = await OrcamentoAsync(c, c.Ana);
        (await servico.EnviarAsync(antigo)).Sucesso.Should().BeTrue();

        // Outro orçamento da mesma página recebe 450 envios mais novos (449 cancelados e o último ativo), gravados direto no banco.
        var novo = await OrcamentoAsync(c, c.Ana);
        var autor = new Autor(a.Usuario.Id, a.Usuario.Nome);
        await using (var banco = a.Banco())
        {
            var o = await banco.Set<OrcamentoDoParticular>().Include(x => x.Itens).SingleAsync(x => x.Id == novo);
            for (var i = 0; i < 450; i++)
            {
                var agora = a.Relogio.Agora.AddHours(1).AddSeconds(i);
                var envio = EnvioDoOrcamento.Enviar(o, EnvioDoOrcamento.Hash(EnvioDoOrcamento.GerarToken()), Hoje, autor, agora);
                if (i < 449) envio.Revogar(autor, agora);
                banco.Add(envio);
            }
            await banco.SaveChangesAsync();
        }
        (await a.Banco().Set<EnvioDoOrcamento>().CountAsync()).Should().Be(451);

        var andamentos = (await servico.AndamentosAsync()).PorOrcamento;
        andamentos.Should().ContainKey(antigo, "o orçamento antigo da página ainda tem a barra de passos");
        (andamentos[antigo].Passo, andamentos[antigo].Revogado).Should().Be((PassoDoOrcamentoNoPortal.Enviado, false));
        andamentos[novo].Revogado.Should().BeFalse("o último envio do orçamento novo é o ativo");
    }

    [FatoComBanco]
    public async Task Sem_permissao_de_agendar_nao_envia_nem_revoga_e_o_token_de_outro_paciente_nao_decide()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await servico.EnviarAsync(orcamento)).Valor!;
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();

        // Quem só vê a recepção não envia nem cancela o link: segunda barreira, a tela já escondia a ação.
        a.Usuario.Entrar("Paula Só Vê", [PermissoesDaRecepcao.Ver]);
        var envio = await servico.EnviarAsync(orcamento);
        envio.Sucesso.Should().BeFalse();
        envio.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        var revoga = await servico.RevogarAsync(orcamento);
        revoga.Sucesso.Should().BeFalse();
        revoga.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        var gravado = await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync();
        (gravado.HashDoToken, gravado.RevogadoEm).Should().Be((EnvioDoOrcamento.Hash(link.Token), (DateTimeOffset?)null), "nada foi reenviado nem cancelado");

        // O token da Ana na sessão da Bruna não aceita nem recusa: responde como se não existisse e não grava.
        var aceite = await servico.AceitarAsync(c.Bruna, link.Token, "192.168.0.9");
        (aceite.Sucesso, aceite.Mensagem).Should().Be((false, ServicoDoOrcamentoNoPortal.FraseNaoEncontrado));
        var recusa = await servico.RecusarAsync(c.Bruna, link.Token, "não fui eu", "192.168.0.9");
        (recusa.Sucesso, recusa.Mensagem).Should().Be((false, ServicoDoOrcamentoNoPortal.FraseNaoEncontrado));
        var depois = await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync();
        (depois.AceitoEm, depois.RecusadoEm, depois.MotivoDaRecusa).Should().Be(((DateTimeOffset?)null, (DateTimeOffset?)null, (string?)null));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes, "nenhum ato recusado deixa trilha");
    }

    [FatoComBanco]
    public async Task Com_Orcamentos_desligado_o_link_ja_enviado_nao_abre_nem_aceita_e_o_envio_e_recusado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await servico.EnviarAsync(orcamento)).Valor!;

        var banco = a.Banco();
        var regra = await banco.Set<RegraDeRecurso>().SingleAsync(r => r.Chave == CatalogoDeRecursos.Orcamentos);
        regra.Mudar(false, CDML.Dominio.Financeiro.Autor.Sistema, a.Relogio.Agora);
        await banco.SaveChangesAsync();
        a.Servico<CacheDosRecursos>().Invalidar();

        (await servico.AbrirAsync(c.Ana, link.Token)).Should().BeNull("desligado responde como se o orçamento não existisse");
        var aceite = await servico.AceitarAsync(c.Ana, link.Token, null);
        (aceite.Sucesso, aceite.Mensagem).Should().Be((false, ServicoDoOrcamentoNoPortal.FraseNaoEncontrado));
        (await servico.RecusarAsync(c.Ana, link.Token, null, null)).Sucesso.Should().BeFalse();
        var reenvio = await servico.EnviarAsync(orcamento, link.EnvioId);
        (reenvio.Sucesso, reenvio.Mensagem).Should().Be((false, ServicoDoOrcamentoNoPortal.FraseDesligado));
        var envio = await a.Banco().Set<EnvioDoOrcamento>().SingleAsync(e => e.OrcamentoId == orcamento);
        (envio.VistoEm, envio.AceitoEm, envio.RecusadoEm, envio.RevogadoEm).Should().Be(((DateTimeOffset?)null, (DateTimeOffset?)null, (DateTimeOffset?)null, (DateTimeOffset?)null), "nada gravado");
    }

    [FatoComBanco]
    public async Task Aceitar_numa_aba_e_recusar_na_outra_diz_que_o_paciente_ja_aceitou()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await servico.EnviarAsync(orcamento)).Valor!;

        (await servico.AceitarAsync(c.Ana, link.Token, null)).Sucesso.Should().BeTrue();
        var recusa = await a.Servico<IServicoDoOrcamentoNoPortal>().RecusarAsync(c.Ana, link.Token, null, null);
        (recusa.Sucesso, recusa.Mensagem).Should().Be((false, ServicoDoOrcamentoNoPortal.FraseJaAceitou));
    }
}

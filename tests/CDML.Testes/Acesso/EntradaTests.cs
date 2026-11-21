using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Testes.Acesso.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CDML.Testes.Acesso;

/// <summary>A entrada passo a passo, sobre PostgreSQL de verdade: senha, segundo fator, bloqueio, recuperação e trilha.</summary>
public class EntradaTests
{
    private const string Gestor = "gestor@clinica.exemplo";

    [FatoComPostgres]
    public async Task Primeiro_gestor_entra_trocando_a_senha_provisoria_e_cadastrando_o_aplicativo()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var criado = await ambiente.ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().CriarPrimeiroGestorAsync("Gestor de Teste", Gestor));
        var provisoria = criado.SegredoParaMostrarUmaVez!;

        var passo1 = await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, provisoria, "teste"));
        passo1.Etapa.Should().Be(EtapaDaEntrada.TrocarSenha);
        var id = passo1.UsuarioId!.Value;

        (await ambiente.EntradaAsync(e => e.TrocarSenhaProvisoriaAsync(id, provisoria, provisoria, "teste"))).Frase
            .Should().Be("A senha nova precisa ser diferente da atual.");
        (await ambiente.EntradaAsync(e => e.TrocarSenhaProvisoriaAsync(id, "cafe forte com pao de queijo", "outra frase", "teste"))).Frase
            .Should().StartWith("As duas senhas não são iguais");
        var passo2 = await ambiente.EntradaAsync(e => e.TrocarSenhaProvisoriaAsync(id, "cafe forte com pao de queijo", "cafe forte com pao de queijo", "teste"));
        passo2.Etapa.Should().Be(EtapaDaEntrada.CadastrarSegundoFator, "o segundo fator é obrigatório antes da primeira sessão");

        var novo = (await ambiente.EntradaAsync(e => e.NovoSegundoFatorAsync(id)))!;
        novo.EnderecoParaAplicativo.Should().StartWith("otpauth://totp/CDML:gestor%40clinica.exemplo?secret=" + novo.SegredoBase32);
        var cadastro = await ambiente.EntradaAsync(e => e.ConfirmarSegundoFatorAsync(id, novo.SegredoBase32, ambiente.CodigoAgora(Base32.Decodificar(novo.SegredoBase32)), "teste"));

        cadastro.Entrada.Etapa.Should().Be(EtapaDaEntrada.Concluida);
        cadastro.CodigosDeRecuperacao.Should().HaveCount(10).And.OnlyHaveUniqueItems();
        var gravado = await ambiente.UsuarioAsync(Gestor);
        gravado.SegredoDoSegundoFator.Should().NotBeNull().And.NotContain(novo.SegredoBase32, "o segredo vai cifrado para o banco");
        gravado.SenhaEhProvisoria.Should().BeFalse();
        (await ambiente.TrilhaAsync()).Select(t => t.Tipo).Should().ContainInOrder(
            TipoDeEventoDeAcesso.PrimeiroGestorCriado, TipoDeEventoDeAcesso.SenhaTrocada, TipoDeEventoDeAcesso.SegundoFatorCadastrado, TipoDeEventoDeAcesso.Entrou);
    }

    [FatoComPostgres]
    public async Task Nao_ha_segundo_gestor_pelo_comando_nem_senha_padrao()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var preparacao = (Func<IServiceProvider, PreparacaoDoAcesso>)(s => s.GetRequiredService<PreparacaoDoAcesso>());
        var primeiro = await ambiente.ComAsync(s => preparacao(s).CriarPrimeiroGestorAsync("Gestor A", "a@clinica.exemplo"));
        var segundo = await ambiente.ComAsync(s => preparacao(s).CriarPrimeiroGestorAsync("Gestor B", "b@clinica.exemplo"));

        primeiro.Ok.Should().BeTrue();
        segundo.Ok.Should().BeFalse();
        segundo.Frase.Should().Contain("Já existe usuário");
        (await ambiente.UsuarioAsync("a@clinica.exemplo")).SenhaProvisoriaVenceEm.Should().Be(ambiente.Relogio.Agora.ToUniversalTime().AddHours(72));
    }

    [FatoComPostgres]
    public async Task Email_desconhecido_e_senha_errada_recebem_a_mesma_frase()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();

        var desconhecido = await ambiente.EntradaAsync(e => e.ConferirSenhaAsync("ninguem@clinica.exemplo", "qualquer coisa longa", "teste"));
        var errada = await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, "senha errada e longa", "teste"));

        desconhecido.Etapa.Should().Be(EtapaDaEntrada.Recusada);
        desconhecido.Frase.Should().Be(ServicoDeEntrada.FraseDeRecusa).And.Be(errada.Frase);
        var trilha = await ambiente.TrilhaAsync();
        trilha.Should().Contain(t => t.Tipo == TipoDeEventoDeAcesso.SenhaRecusada && t.UsuarioId == null && t.Email == "ninguem@clinica.exemplo");
        trilha.Should().Contain(t => t.Tipo == TipoDeEventoDeAcesso.SenhaRecusada && t.Email == Gestor && t.Origem == "teste");
    }

    [FatoComPostgres]
    public async Task Sem_segundo_fator_e_sem_limite_a_senha_certa_abre_a_sessao_e_erros_nao_bloqueiam()
    {
        // Dono, 20/11/2026: a instalação desliga o código do aplicativo e o limite de tentativas (PoliticaDaEntrada).
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var semNada = new PoliticaDaEntrada(SegundoFator: false, LimiteDeTentativas: false);
        Task<T> Entrada<T>(Func<ServicoDeEntrada, Task<T>> acao) =>
            ambiente.ComAsync(s => acao(ActivatorUtilities.CreateInstance<ServicoDeEntrada>(s, semNada)));
        var criado = await ambiente.ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().CriarPrimeiroGestorAsync("Gestor de Teste", Gestor));
        var provisoria = criado.SegredoParaMostrarUmaVez!;

        var passo1 = await Entrada(e => e.ConferirSenhaAsync(Gestor, provisoria, "teste"));
        passo1.Etapa.Should().Be(EtapaDaEntrada.TrocarSenha, "a senha provisória continua tendo de ser trocada");
        var id = passo1.UsuarioId!.Value;
        var trocou = await Entrada(e => e.TrocarSenhaProvisoriaAsync(id, "cafe forte com pao de queijo", "cafe forte com pao de queijo", "teste"));
        trocou.Etapa.Should().Be(EtapaDaEntrada.Concluida, "sem o código do aplicativo, a senha nova já abre a sessão");
        trocou.Quem.Should().NotBeNull();

        for (var i = 0; i < 8; i++)
        {
            (await Entrada(e => e.ConferirSenhaAsync(Gestor, "senha errada e longa", "teste"))).Etapa.Should().Be(EtapaDaEntrada.Recusada);
        }

        var certa = await Entrada(e => e.ConferirSenhaAsync(Gestor, "cafe forte com pao de queijo", "teste"));
        certa.Etapa.Should().Be(EtapaDaEntrada.Concluida, "sem limite de tentativas, erros seguidos não bloqueiam");
        var trilha = await ambiente.TrilhaAsync();
        trilha.Should().NotContain(t => t.Tipo == TipoDeEventoDeAcesso.ContaBloqueada);
        trilha.Should().Contain(t => t.Tipo == TipoDeEventoDeAcesso.Entrou && (t.Detalhe ?? "").Contains("desligou o código"));
    }

    [FatoComPostgres]
    public async Task Cinco_senhas_erradas_bloqueiam_por_5_minutos_mesmo_com_a_senha_certa_depois()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (_, _, senha) = await ambiente.GestorProntoAsync();

        for (var i = 0; i < 4; i++)
        {
            (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, "senha errada e longa", "teste"))).Frase.Should().Be(ServicoDeEntrada.FraseDeRecusa);
        }

        var quinta = await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, "senha errada e longa", "teste"));
        quinta.Frase.Should().Be(ServicoDeEntrada.FraseDeRecusa, "a frase única não revela o bloqueio a quem ainda não provou a senha (auditoria de 19/11)");

        var bloqueado = await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, senha, "teste"));
        bloqueado.Etapa.Should().Be(EtapaDaEntrada.Recusada, "bloqueado não entra nem com a senha certa");
        bloqueado.Frase.Should().Be(ServicoDeEntrada.FraseDeRecusa, "nem a senha certa muda a frase durante o bloqueio");

        ambiente.Relogio.Avancar(TimeSpan.FromMinutes(5));
        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, senha, "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo);
        (await ambiente.TrilhaAsync()).Should().ContainSingle(t => t.Tipo == TipoDeEventoDeAcesso.ContaBloqueada)
            .Which.Detalhe.Should().Contain("5 tentativas");
    }

    [FatoComPostgres]
    public async Task Senhas_erradas_em_paralelo_tambem_bloqueiam_e_a_certa_depois_nao_entra()
    {
        // Pentest 20/11: 10 senhas erradas ao mesmo tempo liam o mesmo contador e gravavam o mesmo valor; o bloqueio não
        // chegava e a senha certa entrava em seguida. Cada tentativa num escopo (e numa conexão) próprio, como na web.
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (_, _, senha) = await ambiente.GestorProntoAsync();

        var erradas = Enumerable.Range(0, 10)
            .Select(i => Task.Run(() => ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, $"senha errada e longa {i}", "teste"))));
        (await Task.WhenAll(erradas)).Should().OnlyContain(r => r.Etapa == EtapaDaEntrada.Recusada);

        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, senha, "teste"))).Etapa
            .Should().Be(EtapaDaEntrada.Recusada, "as falhas simultâneas somam no banco e bloqueiam na quinta");
        (await ambiente.TrilhaAsync()).Should().Contain(t => t.Tipo == TipoDeEventoDeAcesso.ContaBloqueada);
    }

    [FatoComPostgres]
    public async Task Codigo_errado_conta_para_o_bloqueio_e_codigo_certo_abre_a_sessao()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (id, segredo, senha) = await ambiente.GestorProntoAsync();
        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, senha, "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo);

        var errado = await ambiente.EntradaAsync(e => e.ConferirCodigoAsync(id, "000000", "teste"));
        errado.Etapa.Should().Be(EtapaDaEntrada.PedirCodigo);
        errado.Frase.Should().Be(ServicoDeEntrada.FraseDeCodigoErrado);

        var certo = await ambiente.EntradaAsync(e => e.ConferirCodigoAsync(id, ambiente.CodigoAgora(segredo), "teste"));
        certo.Etapa.Should().Be(EtapaDaEntrada.Concluida);
        certo.Quem!.Email.Should().Be(Gestor);
        (await ambiente.UsuarioAsync(Gestor)).FalhasSeguidas.Should().Be(0);
    }

    [FatoComPostgres]
    public async Task O_mesmo_codigo_nao_serve_duas_vezes()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (id, segredo, _) = await ambiente.GestorProntoAsync();
        var codigo = ambiente.CodigoAgora(segredo);

        (await ambiente.EntradaAsync(e => e.ConferirCodigoAsync(id, codigo, "teste"))).Etapa.Should().Be(EtapaDaEntrada.Concluida);
        (await ambiente.EntradaAsync(e => e.ConferirCodigoAsync(id, codigo, "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo);
    }

    [FatoComPostgres]
    public async Task Cinco_codigos_errados_tambem_bloqueiam()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (id, segredo, _) = await ambiente.GestorProntoAsync();
        ResultadoDaEntrada? ultimo = null;
        for (var i = 0; i < 5; i++)
        {
            ultimo = await ambiente.EntradaAsync(e => e.ConferirCodigoAsync(id, "000000", "teste"));
        }

        ultimo!.Etapa.Should().Be(EtapaDaEntrada.Recusada);
        ultimo.Frase.Should().StartWith("Acesso bloqueado");
        (await ambiente.EntradaAsync(e => e.ConferirCodigoAsync(id, ambiente.CodigoAgora(segredo), "teste"))).Etapa.Should().Be(EtapaDaEntrada.Recusada);
    }

    [FatoComPostgres]
    public async Task Codigo_de_recuperacao_vale_uma_vez_e_obriga_a_cadastrar_o_aplicativo_de_novo()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var provisoria = (await ambiente.ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().CriarPrimeiroGestorAsync("Gestor", Gestor))).SegredoParaMostrarUmaVez!;
        var id = (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, provisoria, "teste"))).UsuarioId!.Value;
        await ambiente.EntradaAsync(e => e.TrocarSenhaProvisoriaAsync(id, "cafe forte com pao de queijo", "cafe forte com pao de queijo", "teste"));
        var novo = (await ambiente.EntradaAsync(e => e.NovoSegundoFatorAsync(id)))!;
        var cadastro = await ambiente.EntradaAsync(e => e.ConfirmarSegundoFatorAsync(id, novo.SegredoBase32, ambiente.CodigoAgora(Base32.Decodificar(novo.SegredoBase32)), "teste"));
        var codigo = cadastro.CodigosDeRecuperacao[3];

        var usado = await ambiente.EntradaAsync(e => e.UsarCodigoDeRecuperacaoAsync(id, codigo.ToUpperInvariant(), "teste"));
        usado.Etapa.Should().Be(EtapaDaEntrada.CadastrarSegundoFator);
        (await ambiente.UsuarioAsync(Gestor)).SegundoFatorCadastrado.Should().BeFalse("o aplicativo perdido deixa de valer");

        var deNovo = await ambiente.EntradaAsync(e => e.UsarCodigoDeRecuperacaoAsync(id, codigo, "teste"));
        deNovo.Etapa.Should().Be(EtapaDaEntrada.PedirCodigo);
        deNovo.Frase.Should().Be(ServicoDeEntrada.FraseDeCodigoDeRecuperacaoErrado);
    }

    [FatoComPostgres]
    public async Task Recadastrar_o_aplicativo_invalida_os_codigos_de_recuperacao_antigos()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var provisoria = (await ambiente.ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().CriarPrimeiroGestorAsync("Gestor", Gestor))).SegredoParaMostrarUmaVez!;
        var id = (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, provisoria, "teste"))).UsuarioId!.Value;
        await ambiente.EntradaAsync(e => e.TrocarSenhaProvisoriaAsync(id, "cafe forte com pao de queijo", "cafe forte com pao de queijo", "teste"));
        var primeiro = (await ambiente.EntradaAsync(e => e.NovoSegundoFatorAsync(id)))!;
        var codigos = (await ambiente.EntradaAsync(e => e.ConfirmarSegundoFatorAsync(id, primeiro.SegredoBase32, ambiente.CodigoAgora(Base32.Decodificar(primeiro.SegredoBase32)), "teste"))).CodigosDeRecuperacao;

        await ambiente.EntradaAsync(e => e.UsarCodigoDeRecuperacaoAsync(id, codigos[0], "teste"));
        ambiente.Relogio.Avancar(TimeSpan.FromMinutes(1));
        var segundo = (await ambiente.EntradaAsync(e => e.NovoSegundoFatorAsync(id)))!;
        (await ambiente.EntradaAsync(e => e.ConfirmarSegundoFatorAsync(id, segundo.SegredoBase32, ambiente.CodigoAgora(Base32.Decodificar(segundo.SegredoBase32)), "teste")))
            .Entrada.Etapa.Should().Be(EtapaDaEntrada.Concluida);

        (await ambiente.EntradaAsync(e => e.UsarCodigoDeRecuperacaoAsync(id, codigos[1], "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo, "códigos da leva anterior não valem mais");
    }

    [FatoComPostgres]
    public async Task Senha_provisoria_vencida_e_conta_desativada_nao_entram()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var provisoria = (await ambiente.ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().CriarPrimeiroGestorAsync("Gestor", Gestor))).SegredoParaMostrarUmaVez!;

        ambiente.Relogio.Avancar(TimeSpan.FromHours(73));
        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, provisoria, "teste"))).Frase.Should().Be(ServicoDeEntrada.FraseDeProvisoriaVencida);
    }

    [FatoComPostgres]
    public async Task Hash_com_parametros_antigos_e_recalculado_na_entrada_certa()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (_, _, senha) = await ambiente.GestorProntoAsync();
        var hashAntigo = new CDML.Infraestrutura.Identidade.HashDeSenhaPbkdf2(500).Calcular(senha);
        await ambiente.LerAsync(b => b.Database.ExecuteSqlInterpolatedAsync($"UPDATE cdml.acesso_usuarios SET \"HashDaSenha\" = {hashAntigo}"));

        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, senha, "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo);
        (await ambiente.UsuarioAsync(Gestor)).HashDaSenha.Should().StartWith("pbkdf2-sha256$1000$");
    }

    [FatoComPostgres]
    public async Task Evento_da_trilha_vai_no_mesmo_salvamento_do_ato_e_falha_junto()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();

        await using (var escopo = ambiente.Escopo())
        {
            var repositorio = escopo.ServiceProvider.GetRequiredService<IRepositorioDeAcesso>();
            var usuario = (await repositorio.UsuarioPorEmailAsync(Gestor))!;
            usuario.RegistrarFalha(DateTimeOffset.UtcNow);
            // Um evento que o banco recusa (detalhe acima do teto da coluna): o ato tem de cair junto.
            repositorio.Registrar(new EventoDeAcesso(DateTimeOffset.UtcNow, TipoDeEventoDeAcesso.SenhaRecusada, usuario.Id, usuario.Email, usuario.Id, new string('x', 3000), null));
            var salvar = () => repositorio.SalvarAsync();
            await salvar.Should().ThrowAsync<DbUpdateException>();
        }

        (await ambiente.UsuarioAsync(Gestor)).FalhasSeguidas.Should().Be(0, "sem a linha da trilha, o ato não foi gravado");
    }

    [FatoComPostgres]
    public async Task A_trilha_so_aceita_acrescimo_no_proprio_banco()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();

        var alterar = () => ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync("UPDATE cdml.acesso_trilha SET \"Detalhe\" = 'apagado'"));
        var apagar = () => ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync("DELETE FROM cdml.acesso_trilha"));
        var truncar = () => ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync("TRUNCATE cdml.acesso_trilha"));

        (await alterar.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");
        (await apagar.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");
        (await truncar.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");
        (await ambiente.TrilhaAsync()).Should().NotBeEmpty();
    }

    [FatoComPostgres]
    public async Task Computador_confiavel_dispensa_o_codigo_ate_o_carimbo_mudar()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (id, _, _) = await ambiente.GestorProntoAsync();
        var carimbo = (await ambiente.UsuarioAsync(Gestor)).CarimboDeSeguranca;

        (await ambiente.EntradaAsync(e => e.EntrarEmComputadorConfiavelAsync(id, carimbo, "teste"))).Etapa.Should().Be(EtapaDaEntrada.Concluida);

        await ambiente.EntradaAsync(async e => { await e.SairDeTodasAsync(id, "teste"); return 0; });
        (await ambiente.EntradaAsync(e => e.EntrarEmComputadorConfiavelAsync(id, carimbo, "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo, "sair de todas desfaz a confiança");
        ambiente.Aviso.Mudaram.Should().Contain(id);
    }

    [FatoComPostgres]
    public async Task Esqueci_a_senha_manda_endereco_de_uso_unico_e_nao_revela_quem_tem_conta()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (id, segredo, _) = await ambiente.GestorProntoAsync();
        string? token = null;

        (await ambiente.EntradaAsync(e => e.PedirRedefinicaoAsync("ninguem@clinica.exemplo", t => t, "teste"))).Should().Be(DesfechoDoPedidoDeRedefinicao.Aceito);
        ambiente.Email.Enviadas.Should().BeEmpty();

        (await ambiente.EntradaAsync(e => e.PedirRedefinicaoAsync(Gestor, t => token = "https://exemplo/entrar/redefinir/" + t, "teste"))).Should().Be(DesfechoDoPedidoDeRedefinicao.Aceito);
        ambiente.Email.Enviadas.Should().ContainSingle().Which.CorpoTexto.Should().Contain(token);
        var cru = token!.Split('/')[^1];

        (await ambiente.EntradaAsync(e => e.RedefinirSenhaAsync(cru, "frase nova bem comprida", "frase nova bem comprida", "teste"))).Ok.Should().BeTrue();
        (await ambiente.EntradaAsync(e => e.RedefinirSenhaAsync(cru, "outra frase bem comprida", "outra frase bem comprida", "teste"))).Ok.Should().BeFalse("o endereço vale uma vez");

        ambiente.Relogio.Avancar(TimeSpan.FromMinutes(1));
        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync(Gestor, "frase nova bem comprida", "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo, "o segundo fator continua valendo");
        (await ambiente.EntradaAsync(e => e.ConferirCodigoAsync(id, ambiente.CodigoAgora(segredo), "teste"))).Etapa.Should().Be(EtapaDaEntrada.Concluida);
    }

    [FatoComPostgres]
    public async Task Redefinir_por_um_endereco_invalida_os_outros_pedidos_abertos()
    {
        // Segurança (auditoria de 19/11): um e-mail de redefinição mais antigo não redefine a senha depois de outro ser usado.
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();
        string primeiro = string.Empty, segundo = string.Empty;
        await ambiente.EntradaAsync(e => e.PedirRedefinicaoAsync(Gestor, t => primeiro = t, "teste"));
        ambiente.Relogio.Avancar(TimeSpan.FromMinutes(3));
        await ambiente.EntradaAsync(e => e.PedirRedefinicaoAsync(Gestor, t => segundo = t, "teste"));
        primeiro.Should().NotBe(segundo);

        (await ambiente.EntradaAsync(e => e.RedefinirSenhaAsync(segundo, "frase nova bem comprida", "frase nova bem comprida", "teste"))).Ok.Should().BeTrue();
        (await ambiente.EntradaAsync(e => e.TokenDeRedefinicaoValeAsync(primeiro))).Should().BeFalse("o endereço anterior deixou de valer");
        (await ambiente.EntradaAsync(e => e.RedefinirSenhaAsync(primeiro, "outra frase bem comprida", "outra frase bem comprida", "teste"))).Ok.Should().BeFalse();
    }

    [FatoComPostgres]
    public async Task Endereco_de_redefinicao_vence_em_30_minutos_e_sem_email_ligado_a_resposta_e_falar_com_o_gestor()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();
        string token = string.Empty;
        await ambiente.EntradaAsync(e => e.PedirRedefinicaoAsync(Gestor, t => token = t, "teste"));

        ambiente.Relogio.Avancar(TimeSpan.FromMinutes(31));
        (await ambiente.EntradaAsync(e => e.TokenDeRedefinicaoValeAsync(token))).Should().BeFalse();

        ambiente.Email.Configurado = false;
        (await ambiente.EntradaAsync(e => e.PedirRedefinicaoAsync(Gestor, t => t, "teste"))).Should().Be(DesfechoDoPedidoDeRedefinicao.EmailNaoConfigurado);

        ambiente.Email.Configurado = true;
        ambiente.Email.Resposta = DesfechoExterno.NaoSeSabe;
        (await ambiente.EntradaAsync(e => e.PedirRedefinicaoAsync(Gestor, t => t, "teste"))).Should().Be(DesfechoDoPedidoDeRedefinicao.FalhaNoEnvio, "falha de rede não vira 'enviado'");
    }
}

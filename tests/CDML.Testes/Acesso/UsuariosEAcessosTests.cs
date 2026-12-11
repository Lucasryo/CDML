using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using CDML.Infraestrutura.Identidade;
using CDML.Testes.Acesso.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Fat = CDML.Aplicacao.Faturamento.PermissoesDoFaturamento;
using Fin = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;
using Integ = CDML.Aplicacao.Integracoes.PermissoesDasIntegracoes;

namespace CDML.Testes.Acesso;

/// <summary>O que o gestor faz na tela de acessos, sobre PostgreSQL de verdade. Inclui a segunda barreira: o serviço recusa sem a permissão.</summary>
public class UsuariosEAcessosTests
{
    [FatoComPostgres]
    public async Task Os_perfis_de_partida_existem_e_o_master_tem_todas_as_permissoes()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (id, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(id);

        var perfis = await ambiente.UsuariosAsync(s => s.PerfisAsync());

        perfis.Select(p => p.Nome).Should().Equal("Master", "Gerente", "Financeiro", "Recepção", "Profissional", "Enfermagem", "Painel de chamada");
        perfis.Single(p => p.Nome == "Master").Permissoes.Should().BeEquivalentTo(ambiente.Catalogo.Codigos);
        perfis.Single(p => p.Nome == "Gerente").Permissoes.Should().BeEquivalentTo(PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, ambiente.Catalogo));
        perfis.Single(p => p.Nome == "Gerente").Permissoes.Should().NotContain(PermissoesDoAcesso.Gerenciar);
        perfis.Should().OnlyContain(p => p.OQueVe.Length > 0);
        ambiente.UsuarioAtual.Permissoes.Should().Contain(PermissoesDoAcesso.Gerenciar);
        (await ambiente.UsuariosAsync(s => s.ListarAsync())).Single().Perfil.Should().Be("Master", "o primeiro gestor entra no Master");
    }

    [FatoComPostgres]
    public async Task O_Gestor_de_quem_ja_usa_vira_Master_uma_vez_com_evento_e_sem_perder_nada()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (id, _, _) = await ambiente.GestorProntoAsync();
        // Como estava antes desta entrega: o perfil se chamava Gestor e só existiam Gestor, Financeiro e Faturamento.
        await ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync(
            "DELETE FROM cdml.acesso_perfis WHERE \"Partida\" IN (4, 8, 16); UPDATE cdml.acesso_perfis SET \"Nome\" = 'Gestor' WHERE \"TodasAsPermissoes\""));
        Task<int> Preparar() => ambiente.ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().PrepararAsync());

        await Preparar();
        await Preparar();

        var perfis = await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().ToListAsync());
        perfis.Select(p => p.Nome).Should().BeEquivalentTo("Master", "Gerente", "Financeiro", "Recepção", "Profissional", "Enfermagem", "Painel de chamada");
        var master = perfis.Single(p => p.TodasAsPermissoes);
        master.Nome.Should().Be("Master");
        (await ambiente.UsuarioAsync("gestor@clinica.exemplo")).PerfilId.Should().Be(master.Id, "quem era Gestor continua no mesmo perfil, agora Master");
        perfis.Single(p => p.Partida == PerfilDePartida.Gerente).Permissoes.Should().BeEquivalentTo(PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, ambiente.Catalogo),
            "o Gerente que nasce depois já nasce com toda a operação");
        perfis.Single(p => p.Partida == PerfilDePartida.Recepcao).Permissoes.Should().BeEquivalentTo(PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, ambiente.Catalogo),
            "a Recepção que nasce numa instalação que já existe vem com as permissões da recepção");
        perfis.Single(p => p.Partida == PerfilDePartida.Recepcao).Permissoes.Should().OnlyContain(c => c.StartsWith("Recepcao.", StringComparison.Ordinal) || c.StartsWith("Recados.", StringComparison.Ordinal) || c.StartsWith("Treinamento.", StringComparison.Ordinal)
            || c == "Consultorio.VerEImprimirEvolucoes" || c == "Consultorio.VerEImprimirDocumentos" || c == "Consultorio.Anexar" || c == Fin.CorrigirFormaDePagamento,
            "nenhuma noção de finanças além de corrigir a forma do que recebeu (dono, 10/12/2026); os recados internos e o treinamento são de toda a equipe; ver e imprimir as evoluções (22/11/2026), anexar os exames trazidos (v100, 01/12/2026) e ver e imprimir os documentos emitidos (v118) são decisões do dono");
        var trilha = await ambiente.TrilhaAsync();
        trilha.Should().ContainSingle(t => t.Tipo == TipoDeEventoDeAcesso.PerfilAlterado && t.Detalhe.Contains("passa a se chamar Master"), "a renomeação acontece uma vez");
        trilha.Should().ContainSingle(t => t.Tipo == TipoDeEventoDeAcesso.PerfilAlterado && t.Detalhe.Contains("Perfis de partida criados: Gerente, Recepção, Profissional"));
        _ = id;
    }

    [FatoComPostgres]
    public async Task Administrar_acessos_e_so_do_Master_nem_perfil_nem_pessoa_recebem()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var perfis = await ambiente.UsuariosAsync(s => s.PerfisAsync());
        var gerente = perfis.Single(p => p.Nome == "Gerente");
        var master = perfis.Single(p => p.Nome == "Master");

        var noPerfil = await ambiente.UsuariosAsync(s => s.DefinirPermissoesDoPerfilAsync(gerente.Id, [.. gerente.Permissoes, PermissoesDoAcesso.Gerenciar]));
        noPerfil.Ok.Should().BeFalse();
        noPerfil.Frase.Should().Be(ServicoDeUsuarios.FraseSoDoMaster);

        await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa Gerente", "g@clinica.exemplo", gerente.Id));
        var pessoa = await ambiente.UsuarioAsync("g@clinica.exemplo");
        (await ambiente.UsuariosAsync(s => s.DefinirAcessosAsync(pessoa.Id, gerente.Id, [.. gerente.Permissoes, PermissoesDoAcesso.VerHistorico]))).Frase
            .Should().Be(ServicoDeUsuarios.FraseSoDoMaster);
        (await ambiente.UsuariosAsync(s => s.DefinirAcessosAsync(pessoa.Id, gerente.Id, [.. gerente.Permissoes, CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Configurar]))).Ok
            .Should().BeTrue("configuração sensível o Master pode delegar, uma a uma");
        (await ambiente.UsuariosAsync(s => s.DefinirAcessosAsync(pessoa.Id, master.Id, []))).Ok.Should().BeTrue("para administrar acessos, a pessoa passa ao Master");
    }

    [FatoComPostgres]
    public async Task Perfil_com_codigo_de_funcao_que_saiu_do_sistema_abre_e_salva_sem_desconhecida()
    {
        // A triagem e os exames em parceria saíram em 22/11/2026: o perfil gravado antes ainda guarda os códigos antigos.
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        const string antiga = "Recepcao.PedirExameEmParceria";
        await ambiente.LerAsync(async b =>
        {
            var recepcao = await b.Set<Perfil>().SingleAsync(p => p.Partida == PerfilDePartida.Recepcao);
            recepcao.DefinirPermissoes([.. recepcao.Permissoes, antiga]);
            return await b.SaveChangesAsync();
        });
        await ambiente.SerAsync(gestor);

        var linha = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Partida == PerfilDePartida.Recepcao);
        linha.Permissoes.Should().NotContain(antiga, "a tela não mostra o que saiu do sistema");
        var salvar = await ambiente.UsuariosAsync(s => s.DefinirPermissoesDoPerfilAsync(linha.Id, linha.Permissoes));
        salvar.Ok.Should().BeTrue("salvar o perfil como a tela o mostra não recusa por \"Permissão desconhecida\": {0}", salvar.Frase);

        await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa Recepção", "r@clinica.exemplo", linha.Id));
        var pessoa = await ambiente.UsuarioAsync("r@clinica.exemplo");
        var acessos = (await ambiente.UsuariosAsync(s => s.AcessosAsync(pessoa.Id)))!;
        (acessos.DoPerfil.Contains(antiga) || acessos.Efetivas.Contains(antiga)).Should().BeFalse();
        (await ambiente.UsuariosAsync(s => s.DefinirAcessosAsync(pessoa.Id, linha.Id, acessos.Efetivas))).Ok.Should().BeTrue();
    }

    [FatoComPostgres]
    public async Task Sem_permissao_o_servico_recusa_mesmo_que_a_tela_deixe_passar()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var faturamento = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Nome == "Financeiro").Id;
        (await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa do Faturamento", "fat@clinica.exemplo", faturamento))).Ok.Should().BeTrue();

        ambiente.UsuarioAtual.Permissoes.Clear(); // agora quem chama não pode gerenciar

        var criar = await ambiente.UsuariosAsync(s => s.CriarAsync("Intrusa", "intrusa@clinica.exemplo", faturamento));
        criar.Ok.Should().BeFalse();
        criar.Frase.Should().Be(ServicoDeUsuarios.FraseSemPermissao);
        var listar = () => ambiente.UsuariosAsync(s => s.ListarAsync());
        await listar.Should().ThrowAsync<AcessoNegadoException>();
        var fat = await ambiente.UsuarioAsync("fat@clinica.exemplo");
        (await ambiente.UsuariosAsync(s => s.DefinirAcessosAsync(fat.Id, faturamento, [PermissoesDoAcesso.Gerenciar]))).Ok.Should().BeFalse();
        (await ambiente.LerAsync(b => b.Set<Usuario>().CountAsync())).Should().Be(2, "nada foi criado sem permissão");
    }

    [FatoComPostgres]
    public async Task Pessoas_da_equipe_conta_so_quem_nao_e_Master_e_quem_nao_administra_acessos_tambem_le()
    {
        // UX (19/11): o passo "Usuários" da primeira configuração fecha também para o Gerente; ele só lê o número.
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        (await ambiente.UsuariosAsync(s => s.PessoasDaEquipeAtivasAsync())).Should().Be(0, "só o Master entra");
        var financeiro = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Nome == "Financeiro").Id;
        (await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa do Financeiro", "fin@clinica.exemplo", financeiro))).Ok.Should().BeTrue();

        ambiente.UsuarioAtual.Permissoes.Clear(); // quem olha agora não administra acessos
        (await ambiente.UsuariosAsync(s => s.PessoasDaEquipeAtivasAsync())).Should().Be(1);
    }

    [FatoComPostgres]
    public async Task Pessoa_criada_pelo_gestor_entra_com_a_senha_provisoria_e_cadastra_o_aplicativo()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var financeiro = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Nome == "Financeiro").Id;

        var criado = await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa do Financeiro", " Fin@Clinica.Exemplo ", financeiro));
        (await ambiente.UsuariosAsync(s => s.CriarAsync("Outra", "fin@clinica.exemplo", financeiro))).Frase.Should().Be("Já existe um usuário com esse e-mail.");

        var (id, _, _) = await ambiente.LevarAteASessaoAsync("fin@clinica.exemplo", criado.SegredoParaMostrarUmaVez!, "frase da pessoa do financeiro");
        var linha = (await ambiente.UsuariosAsync(s => s.ListarAsync())).Single(u => u.Id == id);
        linha.Perfil.Should().Be("Financeiro");
        linha.SegundoFatorCadastrado.Should().BeTrue();
        (await ambiente.TrilhaAsync()).Should().Contain(t => t.Tipo == TipoDeEventoDeAcesso.UsuarioCriado && t.UsuarioId == id && t.AutorId == gestor);
    }

    [FatoComPostgres]
    public async Task Acessos_por_pessoa_guardam_so_a_diferenca_para_o_perfil()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var perfis = await ambiente.UsuariosAsync(s => s.PerfisAsync());
        var financeiro = perfis.Single(p => p.Nome == "Financeiro");
        await ambiente.UsuariosAsync(s => s.DefinirPermissoesDoPerfilAsync(financeiro.Id, [Fin.Pagar]));
        await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa", "p@clinica.exemplo", financeiro.Id));
        var pessoa = await ambiente.UsuarioAsync("p@clinica.exemplo");

        // Tira a do perfil e dá uma extra.
        (await ambiente.UsuariosAsync(s => s.DefinirAcessosAsync(pessoa.Id, financeiro.Id, [Fin.Estornar]))).Ok.Should().BeTrue();

        var gravado = await ambiente.UsuarioAsync("p@clinica.exemplo");
        gravado.PermissoesExtras.Should().BeEquivalentTo(Fin.Estornar);
        gravado.PermissoesRetiradas.Should().BeEquivalentTo(Fin.Pagar);
        var acessos = (await ambiente.UsuariosAsync(s => s.AcessosAsync(pessoa.Id)))!;
        acessos.Efetivas.Should().BeEquivalentTo(Fin.Estornar);
        ambiente.Aviso.Mudaram.Should().Contain(pessoa.Id, "o cache relê e a mudança vale na próxima tela");
        (await ambiente.TrilhaAsync()).Should().Contain(t => t.Tipo == TipoDeEventoDeAcesso.AcessosAlterados && t.UsuarioId == pessoa.Id);
    }

    [FatoComPostgres]
    public async Task A_clinica_nunca_fica_sem_quem_gerencie_acessos()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var faturamento = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Nome == "Financeiro").Id;

        var rebaixar = await ambiente.UsuariosAsync(s => s.DefinirAcessosAsync(gestor, faturamento, []));
        rebaixar.Ok.Should().BeFalse();
        rebaixar.Frase.Should().Contain("ficaria sem ninguém que gerencie acessos");

        (await ambiente.UsuariosAsync(s => s.DesativarAsync(gestor))).Frase.Should().Be("Você não pode desativar o seu próprio acesso.");
        var gestorPerfil = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.TodasAsPermissoes).Id;
        (await ambiente.UsuariosAsync(s => s.DefinirPermissoesDoPerfilAsync(gestorPerfil, []))).Frase.Should().Contain("não se altera");
    }

    [FatoComPostgres]
    public async Task Desativar_derruba_a_sessao_e_impede_a_entrada()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var faturamento = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Nome == "Financeiro").Id;
        var criado = await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa", "p@clinica.exemplo", faturamento));
        var (id, _, senha) = await ambiente.LevarAteASessaoAsync("p@clinica.exemplo", criado.SegredoParaMostrarUmaVez!, "frase longa da pessoa");
        var carimbo = (await ambiente.UsuarioAsync("p@clinica.exemplo")).CarimboDeSeguranca;

        (await ambiente.UsuariosAsync(s => s.DesativarAsync(id))).Ok.Should().BeTrue();

        var depois = await ambiente.UsuarioAsync("p@clinica.exemplo");
        depois.Ativo.Should().BeFalse();
        depois.CarimboDeSeguranca.Should().NotBe(carimbo, "o carimbo novo derruba toda sessão aberta");
        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync("p@clinica.exemplo", senha, "teste"))).Frase.Should().Be(ServicoDeEntrada.FraseDeContaInativa);
    }

    [FatoComPostgres]
    public async Task Codigo_avulso_do_gestor_vale_24_horas_para_quem_perdeu_o_celular()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var faturamento = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Nome == "Financeiro").Id;
        var criado = await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa", "p@clinica.exemplo", faturamento));
        var (id, _, senha) = await ambiente.LevarAteASessaoAsync("p@clinica.exemplo", criado.SegredoParaMostrarUmaVez!, "frase longa da pessoa");

        var avulso = (await ambiente.UsuariosAsync(s => s.EmitirCodigoDeRecuperacaoAsync(id))).SegredoParaMostrarUmaVez!;
        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync("p@clinica.exemplo", senha, "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo);

        ambiente.Relogio.Avancar(TimeSpan.FromHours(25));
        (await ambiente.EntradaAsync(e => e.UsarCodigoDeRecuperacaoAsync(id, avulso, "teste"))).Etapa.Should().Be(EtapaDaEntrada.PedirCodigo, "venceu");

        var outro = (await ambiente.UsuariosAsync(s => s.EmitirCodigoDeRecuperacaoAsync(id))).SegredoParaMostrarUmaVez!;
        (await ambiente.EntradaAsync(e => e.UsarCodigoDeRecuperacaoAsync(id, outro, "teste"))).Etapa.Should().Be(EtapaDaEntrada.CadastrarSegundoFator);
        (await ambiente.TrilhaAsync()).Should().Contain(t => t.Tipo == TipoDeEventoDeAcesso.EntrouComCodigoDeRecuperacao && t.Detalhe.Contains("gestor"));
    }

    [FatoComPostgres]
    public async Task Gestor_desbloqueia_e_cria_senha_provisoria()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var faturamento = (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Nome == "Financeiro").Id;
        var criado = await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa", "p@clinica.exemplo", faturamento));
        var (id, _, _) = await ambiente.LevarAteASessaoAsync("p@clinica.exemplo", criado.SegredoParaMostrarUmaVez!, "frase longa da pessoa");
        for (var i = 0; i < 5; i++)
        {
            await ambiente.EntradaAsync(e => e.ConferirSenhaAsync("p@clinica.exemplo", "errada mas comprida", "teste"));
        }

        (await ambiente.UsuariosAsync(s => s.ListarAsync())).Single(u => u.Id == id).BloqueadoAte.Should().NotBeNull();
        (await ambiente.UsuariosAsync(s => s.DesbloquearAsync(id))).Ok.Should().BeTrue();
        var provisoria = (await ambiente.UsuariosAsync(s => s.RedefinirSenhaAsync(id))).SegredoParaMostrarUmaVez!;

        (await ambiente.EntradaAsync(e => e.ConferirSenhaAsync("p@clinica.exemplo", provisoria, "teste"))).Etapa.Should().Be(EtapaDaEntrada.TrocarSenha);
    }

    [FatoComPostgres]
    public async Task Historico_pede_a_propria_permissao()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);

        (await ambiente.UsuariosAsync(s => s.HistoricoAsync())).Should().Contain(h => h.Tipo == TipoDeEventoDeAcesso.PrimeiroGestorCriado);

        ambiente.UsuarioAtual.Permissoes.Remove(PermissoesDoAcesso.VerHistorico);
        var ler = () => ambiente.UsuariosAsync(s => s.HistoricoAsync());
        await ler.Should().ThrowAsync<AcessoNegadoException>();
    }

    [FatoComPostgres]
    public async Task Permissao_de_modulo_novo_chega_uma_vez_aos_perfis_de_partida_que_a_declaram()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var catalogo = new CatalogoDePermissoes([typeof(AlgoritmosDoAcessoTests.PermissoesDeExemplo), typeof(PermissoesDoAcesso)]);
        Task<int> Preparar() => ambiente.ComAsync(s => new PreparacaoDoAcesso(
            s.GetRequiredService<IRepositorioDeAcesso>(), new HashDeSenhaPbkdf2(1_000), ambiente.Relogio, catalogo, ambiente.Aviso).PrepararAsync());

        (await Preparar()).Should().Be(6, "as 3 de exemplo e as 3 do acesso: Gerenciar, VerHistorico e Recursos");
        var perfis = await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().ToListAsync());
        perfis.Single(p => p.Partida == PerfilDePartida.Financeiro).Permissoes.Should().BeEquivalentTo("Teste.Pagar", "Teste.DarBaixa");
        perfis.Single(p => p.Partida == PerfilDePartida.Gerente).Permissoes.Should().BeEquivalentTo(["Teste.Pagar", "Teste.DarBaixa", "Teste.FecharMes"],
            "o Gerente recebe toda a operação, mesmo a que não o declara; administração de acessos, não");

        // O gestor tira uma permissão do perfil; a próxima partida não a devolve.
        await ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync("UPDATE cdml.acesso_perfis SET \"Permissoes\" = ARRAY['Teste.DarBaixa'] WHERE \"Partida\" = 1"));
        (await Preparar()).Should().Be(0);
        (await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Partida == PerfilDePartida.Financeiro))).Permissoes.Should().BeEquivalentTo("Teste.DarBaixa");
        (await ambiente.TrilhaAsync()).Should().ContainSingle(t => t.Tipo == TipoDeEventoDeAcesso.PermissoesNovasIncorporadas);
    }

    /// <summary>
    /// v114 (dono, 05/12/2026): o estorno virou quatro permissões. Numa instalação que já existe, quem tinha "estornar" passa a ter as
    /// três novas; de quem o Master a tirou (o Gerente), continua sem as três: a permissão nova não devolve o que foi retirado.
    /// </summary>
    [FatoComPostgres]
    public async Task As_permissoes_separadas_do_estorno_vao_para_quem_o_tinha_e_a_retirada_continua_retirada()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();
        string[] novas = [Fin.CancelarDocumentos, Fin.DevolverAoPaciente, Fin.CorrigirFormaDePagamento];
        // Como antes desta versão: as três não existiam; o Financeiro ganhou o estorno à mão e o Gerente ficou sem ele.
        await ambiente.LerAsync(async b =>
        {
            var perfis = await b.Set<Perfil>().ToListAsync();
            var gerente = perfis.Single(p => p.Partida == PerfilDePartida.Gerente);
            gerente.DefinirPermissoes(gerente.Permissoes.Except(novas.Append(Fin.Estornar)));
            var financeiro = perfis.Single(p => p.Partida == PerfilDePartida.Financeiro);
            financeiro.DefinirPermissoes(financeiro.Permissoes.Except(novas).Append(Fin.Estornar));
            var recepcao = perfis.Single(p => p.Partida == PerfilDePartida.Recepcao);
            recepcao.DefinirPermissoes(recepcao.Permissoes.Except(novas));
            await b.SaveChangesAsync();
            return await b.Database.ExecuteSqlRawAsync("DELETE FROM cdml.acesso_permissoes_conhecidas WHERE \"Codigo\" IN ('Financeiro.CancelarDocumentos', 'Financeiro.DevolverAoPaciente', 'Financeiro.CorrigirFormaDePagamento', 'Ajuste.2026-12-10.RecepcaoCorrigeAForma')");
        });

        await PrepararAsync(ambiente);
        await PrepararAsync(ambiente);

        var depois = await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().ToListAsync());
        depois.Single(p => p.Partida == PerfilDePartida.Financeiro).Permissoes.Should().Contain(novas);
        depois.Single(p => p.Partida == PerfilDePartida.Gerente).Permissoes.Should().NotContain(novas.Append(Fin.Estornar));
        // v118 (dono, 10/12/2026): a Recepção corrige a forma, mesmo em quem vem direto de antes da separação; cancelar e devolver, não.
        depois.Single(p => p.Partida == PerfilDePartida.Recepcao).Permissoes.Should().Contain(Fin.CorrigirFormaDePagamento)
            .And.NotContain([Fin.CancelarDocumentos, Fin.DevolverAoPaciente, Fin.Estornar]);
    }

    /// <summary>Uma instalação de antes de 15/11/2026: com o perfil de partida Faturamento (número 2) e o Financeiro sem as guias.</summary>
    private static async Task<Perfil> FaturamentoAntigoAsync(AmbienteDeAcesso ambiente)
    {
        var antigo = new Perfil("Faturamento", false, PreparacaoDoAcesso.PartidaDoFaturamentoAntigo,
            [Fin.Ver, Fin.Receber, Fin.OperarCaixa, Fin.EditarCadastros, Fat.Ver, Fat.Lancar, Fat.Baixar]);
        await ambiente.LerAsync(async b =>
        {
            b.Add(antigo);
            var financeiro = await b.Set<Perfil>().SingleAsync(p => p.Partida == PerfilDePartida.Financeiro);
            financeiro.DefinirPermissoes(financeiro.Permissoes.Where(c => c != Fat.Lancar && c != Fat.Baixar));
            return await b.SaveChangesAsync();
        });
        return antigo;
    }

    private static Task<int> PrepararAsync(AmbienteDeAcesso ambiente) => ambiente.ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().PrepararAsync());

    [FatoComPostgres]
    public async Task Faturamento_sem_ninguem_se_une_ao_Financeiro_e_sai_uma_vez_com_evento()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();
        await FaturamentoAntigoAsync(ambiente);

        await PrepararAsync(ambiente);
        await PrepararAsync(ambiente);

        var perfis = await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().ToListAsync());
        perfis.Select(p => p.Nome).Should().BeEquivalentTo(["Master", "Gerente", "Financeiro", "Recepção", "Profissional", "Enfermagem", "Painel de chamada"], "o perfil que ninguém usa sai inteiro");
        perfis.Should().NotContain(p => p.Partida == PreparacaoDoAcesso.PartidaDoFaturamentoAntigo);
        perfis.Single(p => p.Partida == PerfilDePartida.Financeiro).Permissoes.Should().Contain([Fat.Lancar, Fat.Baixar], "o Financeiro passa a lançar e baixar guias");
        (await ambiente.TrilhaAsync()).Should().ContainSingle(t => t.Detalhe.Contains("Financeiro e Faturamento passam a ser um perfil só") && t.Detalhe.Contains("não tinha ninguém e saiu"));
    }

    [FatoComPostgres]
    public async Task Faturamento_com_gente_vira_perfil_da_clinica_e_ninguem_perde_nem_ganha_acesso()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        var antigo = await FaturamentoAntigoAsync(ambiente);
        await ambiente.SerAsync(gestor);
        await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa Que Fatura", "fat@clinica.exemplo", antigo.Id));

        await PrepararAsync(ambiente);
        await PrepararAsync(ambiente);

        var perfil = await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Id == antigo.Id));
        perfil.Partida.Should().Be(PerfilDePartida.Nenhum, "deixa de receber sozinho as permissões de módulo novo");
        perfil.Permissoes.Should().BeEquivalentTo([Fin.Ver, Fin.Receber, Fin.OperarCaixa, Fin.EditarCadastros, Fat.Ver, Fat.Lancar, Fat.Baixar], "as mesmas permissões");
        (await ambiente.UsuarioAsync("fat@clinica.exemplo")).PerfilId.Should().Be(antigo.Id, "ninguém é movido sem o Master ver");
        (await ambiente.UsuariosAsync(s => s.PerfisAsync())).Single(p => p.Id == antigo.Id).OQueVe.Should().StartWith("Perfil criado pela clínica");
        (await ambiente.TrilhaAsync()).Should().ContainSingle(t => t.Detalhe.Contains("Financeiro e Faturamento passam a ser um perfil só") && t.Detalhe.Contains("o Master decide"));
    }

    [FatoComPostgres]
    public async Task O_Gerente_de_quem_ja_usa_passa_a_configurar_o_financeiro_uma_vez_e_o_Master_pode_tirar()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();
        var chave = PerfisDoSistema.Ajustes.Single(a => a.Permissao == Fin.Configurar).Chave;
        // Como estava antes: o Gerente sem Financeiro.Configurar e o ajuste ainda não visto.
        async Task GerenteSemConfigurarAsync() => await ambiente.LerAsync(async b =>
        {
            var gerente = await b.Set<Perfil>().SingleAsync(p => p.Partida == PerfilDePartida.Gerente);
            gerente.DefinirPermissoes(gerente.Permissoes.Where(c => c != Fin.Configurar));
            return await b.SaveChangesAsync();
        });
        await GerenteSemConfigurarAsync();
        await ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync("DELETE FROM cdml.acesso_permissoes_conhecidas WHERE \"Codigo\" = {0}", chave));

        await PrepararAsync(ambiente);
        Task<Perfil> Gerente() => ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Partida == PerfilDePartida.Gerente));
        (await Gerente()).Permissoes.Should().Contain(Fin.Configurar).And.NotContain(Integ.Configurar, "integrações seguem só do Master");
        (await ambiente.TrilhaAsync()).Should().ContainSingle(t => t.Detalhe.Contains("O Gerente passa a configurar o financeiro"));

        await GerenteSemConfigurarAsync();
        await PrepararAsync(ambiente);
        (await Gerente()).Permissoes.Should().NotContain(Fin.Configurar, "o ajuste vale uma vez: se o Master tira, continua tirado");
    }

    /// <summary>v100 (dono, 01/12/2026): "a recepção anexa e o médico vê". A Recepção de quem já usa recebe o anexar uma vez.</summary>
    [FatoComPostgres]
    public async Task A_Recepcao_de_quem_ja_usa_passa_a_anexar_os_exames_uma_vez()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();
        const string anexar = "Consultorio.Anexar";
        var chave = PerfisDoSistema.Ajustes.Single(a => a.Permissao == anexar && a.Partida == PerfilDePartida.Recepcao).Chave;
        await ambiente.LerAsync(async b =>
        {
            var recepcao = await b.Set<Perfil>().SingleAsync(p => p.Partida == PerfilDePartida.Recepcao);
            recepcao.DefinirPermissoes(recepcao.Permissoes.Where(c => c != anexar));
            return await b.SaveChangesAsync();
        });
        await ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync("DELETE FROM cdml.acesso_permissoes_conhecidas WHERE \"Codigo\" = {0}", chave));

        await PrepararAsync(ambiente);
        (await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Partida == PerfilDePartida.Recepcao))).Permissoes.Should().Contain(anexar);
        (await ambiente.TrilhaAsync()).Should().ContainSingle(t => t.Detalhe.Contains("A recepção anexa os exames"));
    }

    /// <summary>
    /// v118 (dono, 10/12/2026): "a recepção também corrige sozinha". O perfil Recepção que já existe ganha só essa permissão, uma
    /// vez, sem perder nada (nem o que o Master pôs à mão); se o Master a tirar depois, continua tirada.
    /// </summary>
    [FatoComPostgres]
    public async Task A_Recepcao_de_quem_ja_usa_passa_a_corrigir_a_forma_uma_vez()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        await ambiente.GestorProntoAsync();
        var chave = PerfisDoSistema.Ajustes.Single(a => a.Permissao == Fin.CorrigirFormaDePagamento && a.Partida == PerfilDePartida.Recepcao).Chave;
        Task<Perfil> Recepcao() => ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Partida == PerfilDePartida.Recepcao));
        Task<int> Definir(Func<IReadOnlyList<string>, IEnumerable<string>> como) => ambiente.LerAsync(async b =>
        {
            var recepcao = await b.Set<Perfil>().SingleAsync(p => p.Partida == PerfilDePartida.Recepcao);
            recepcao.DefinirPermissoes(como([.. recepcao.Permissoes]));
            return await b.SaveChangesAsync();
        });
        (await Recepcao()).Permissoes.Should().Contain(Fin.CorrigirFormaDePagamento, "a instalação nova já nasce assim");
        // Como na instalação em uso: a permissão já é conhecida, a Recepção não a tem e o Master deu uma outra à mão.
        await Definir(p => p.Where(c => c != Fin.CorrigirFormaDePagamento).Append(Fin.Ver));
        await ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync("DELETE FROM cdml.acesso_permissoes_conhecidas WHERE \"Codigo\" = {0}", chave));
        var antes = (await Recepcao()).Permissoes.ToList();

        await PrepararAsync(ambiente);
        (await Recepcao()).Permissoes.Should().BeEquivalentTo(antes.Append(Fin.CorrigirFormaDePagamento));
        (await ambiente.TrilhaAsync()).Should().ContainSingle(t => t.Detalhe.Contains("A recepção corrige a forma"));

        await Definir(p => p.Where(c => c != Fin.CorrigirFormaDePagamento));
        await PrepararAsync(ambiente);
        (await Recepcao()).Permissoes.Should().NotContain(Fin.CorrigirFormaDePagamento);
    }

    [FatoComPostgres]
    public async Task Permissao_que_nasce_de_outra_chega_a_quem_tinha_a_de_origem_e_a_mais_ninguem()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var perfis = await ambiente.UsuariosAsync(s => s.PerfisAsync());
        var financeiro = perfis.Single(p => p.Partida == PerfilDePartida.Financeiro);
        var recepcao = perfis.Single(p => p.Partida == PerfilDePartida.Recepcao);
        // Como estava antes da separação: o Master deu Financeiro.Configurar a uma pessoa da recepção e ao perfil Financeiro.
        await ambiente.UsuariosAsync(s => s.DefinirPermissoesDoPerfilAsync(financeiro.Id, [.. financeiro.Permissoes, Fin.Configurar]));
        await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa Da Recepção", "rec@clinica.exemplo", recepcao.Id));
        await ambiente.UsuariosAsync(s => s.CriarAsync("Pessoa Do Financeiro", "fin@clinica.exemplo", financeiro.Id));
        var rec = await ambiente.UsuarioAsync("rec@clinica.exemplo");
        var fin = await ambiente.UsuarioAsync("fin@clinica.exemplo");
        await ambiente.LerAsync(async b =>
        {
            (await b.Set<Usuario>().SingleAsync(u => u.Id == rec.Id)).DefinirAcessos(recepcao.Id, [Fin.Configurar], []);
            (await b.Set<Usuario>().SingleAsync(u => u.Id == fin.Id)).DefinirAcessos(financeiro.Id, [], [Fin.Configurar]);
            var gerente = await b.Set<Perfil>().SingleAsync(p => p.Partida == PerfilDePartida.Gerente);
            gerente.DefinirPermissoes(gerente.Permissoes.Where(c => c != Fin.Configurar));   // antes do ajuste de 15/11/2026
            return await b.SaveChangesAsync();
        });
        var ajuste = PerfisDoSistema.Ajustes.Single(a => a.Permissao == Fin.Configurar).Chave;
        await ambiente.LerAsync(b => b.Database.ExecuteSqlRawAsync("DELETE FROM cdml.acesso_permissoes_conhecidas WHERE \"Codigo\" IN ({0}, {1})", Integ.Configurar, ajuste));

        await PrepararAsync(ambiente);

        var depois = await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().ToListAsync());
        depois.Single(p => p.Partida == PerfilDePartida.Financeiro).Permissoes.Should().Contain(Integ.Configurar, "o perfil tinha a de origem");
        depois.Single(p => p.Partida == PerfilDePartida.Gerente).Permissoes.Should().Contain(Fin.Configurar, "o ajuste dá ao Gerente a configuração do financeiro")
            .And.NotContain(Integ.Configurar, "mas não as integrações: o Gerente não tinha a de origem antes do ajuste");
        depois.Single(p => p.Partida == PerfilDePartida.Recepcao).Permissoes.Should().NotContain(Integ.Configurar);
        (await ambiente.UsuarioAsync("rec@clinica.exemplo")).PermissoesExtras.Should().Contain(Integ.Configurar, "a pessoa tinha a de origem como extra");
        (await ambiente.UsuarioAsync("fin@clinica.exemplo")).PermissoesRetiradas.Should().Contain(Integ.Configurar, "a pessoa tinha a de origem retirada");
    }
}

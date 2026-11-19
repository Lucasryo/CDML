using System.Text;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Integracoes.Calendario;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

public class LacunasDasTelasTests
{
    private static MemoryStream Arquivo(string texto) => new(Encoding.UTF8.GetBytes(texto));

    [FatoComBanco]
    public async Task Proximo_passo_traz_chave_estavel_e_rotulo_do_botao()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var vazio = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();
        vazio.Passo!.Tipo.Should().Be(TiposDePendencia.CadastrarContas);
        vazio.Passo.RotuloDoBotao.Should().Be("Cadastrar contas");
        vazio.ProximoPasso.Should().Be(vazio.Passo.Frase);

        await a.ContaAsync("Banco Fictício · movimento");
        (await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync()).Passo!.Tipo.Should().Be(TiposDePendencia.CriarPlanoDeContas);

        await a.PlanoInicialAsync();
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo", TipoDeContraparte.Fornecedor);
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Conta vencida", null, await a.CategoriaAsync("7.01"), new DateOnly(2026, 11, 1), [new ParcelaInformada(80m, new DateOnly(2026, 11, 3))]));
        var painel = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();
        painel.Pendencias.Should().OnlyContain(p => TiposDePendencia.Todos.Contains(p.Tipo));
        painel.Passo!.Tipo.Should().Be(painel.Pendencias[0].Tipo);
        painel.Passo.RotuloDoBotao.Should().Be(painel.Pendencias[0].Acao);
        painel.Pendencias.Select(p => p.Tipo).Should().Contain(TiposDePendencia.PagarVencidas);
    }

    [FatoComBanco]
    public async Task Recorrencia_pausa_cancela_o_futuro_sem_pagamento_e_reativa_sem_gerar_os_meses_da_pausa()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var imob = await a.ContraparteAsync("Imobiliária Exemplo", TipoDeContraparte.Fornecedor);
        var id = (await a.Servico<IServicoDeRecorrencias>().CriarAsync(new NovaRecorrencia(NaturezaDoTitulo.Pagar, imob, "Aluguel", await a.CategoriaAsync("6.01"), 1850m, 10, 1, new DateOnly(2026, 11, 1)))).Valor;
        var novembro = await a.Banco().Set<Titulo>().SingleAsync(t => t.Competencia == new DateOnly(2026, 11, 1));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(novembro.Parcelas[0].Id, banco, new DateOnly(2026, 11, 10), 1850m))).Sucesso.Should().BeTrue();

        (await a.Servico<IServicoDeRecorrencias>().PausarAsync(id, new DateOnly(2026, 10, 1))).Campo.Should().Be("aPartirDe");
        var pausa = await a.Servico<IServicoDeRecorrencias>().PausarAsync(id, new DateOnly(2026, 12, 1));
        pausa.Valor.Should().Be(3, "dezembro, janeiro e fevereiro estavam gerados e sem pagamento");
        (await a.Servico<IServicoDeRecorrencias>().PausarAsync(id)).Mensagem.Should().Contain("já está pausada");
        (await a.Servico<IServicoDeRecorrencias>().GerarPendentesAsync(new DateOnly(2027, 6, 30))).Valor.Should().Be(0, "pausada não gera");
        var item = (await a.Servico<IServicoDeRecorrencias>().ListarAsync()).Single();
        item.Pausada.Should().BeTrue();
        item.PausadaDesde.Should().Be(new DateOnly(2026, 12, 1));

        a.Relogio.Hoje = new DateOnly(2027, 1, 12);
        var volta = await a.Servico<IServicoDeRecorrencias>().ReativarAsync(id, new DateOnly(2027, 2, 1));
        volta.Valor.Should().Be(3, "fevereiro, março e abril (horizonte de 3 meses); janeiro fica de fora");
        var vivos = await a.Banco().Set<Titulo>().Where(t => t.CanceladoEm == null).OrderBy(t => t.Competencia).Select(t => t.Competencia).ToListAsync();
        vivos.Should().Equal(new DateOnly(2026, 11, 1), new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 1), new DateOnly(2027, 4, 1));
        (await a.Banco().Set<Titulo>().CountAsync(t => t.CanceladoEm != null && t.MotivoDoCancelamento == "Recorrência pausada")).Should().Be(3);
        (await a.Servico<IServicoDeRecorrencias>().GerarPendentesAsync()).Valor.Should().Be(0);
    }

    [FatoComBanco]
    public async Task Banco_novo_carrega_o_plano_inicial_uma_vez_e_categoria_com_grupo_novo_nasce_junto_com_trilha()
    {
        // B43 (bloqueia): o banco nasce sem plano de contas; nenhuma categoria entrava porque não havia grupo.
        await using var a = await AmbienteComBanco.CriarAsync();
        var cadastros = a.Servico<IServicoDeCadastrosFinanceiros>();
        (await cadastros.ListarPlanoDeContasAsync()).Should().BeEmpty("banco novo");

        // Grupo novo nasce junto da categoria, no mesmo salvamento.
        var ocupacao = await cadastros.CriarCategoriaNoGrupoAsync("Ocupação", "Aluguel da sala", NaturezaDaCategoria.Despesa);
        ocupacao.Sucesso.Should().BeTrue(ocupacao.Mensagem);
        var outra = await cadastros.CriarCategoriaNoGrupoAsync("ocupação", "Condomínio", NaturezaDaCategoria.Despesa);
        outra.Sucesso.Should().BeTrue("o mesmo grupo, sem diferença de maiúscula, é reaproveitado");
        var plano = await cadastros.ListarPlanoDeContasAsync();
        var grupo = plano.Single(c => !c.AceitaLancamento);
        grupo.Nome.Should().Be("Ocupação");
        plano.Where(c => c.AceitaLancamento).Should().OnlyContain(c => c.PaiId == grupo.Id).And.HaveCount(2);
        (await cadastros.CriarCategoriaNoGrupoAsync("  ", "Sem grupo", NaturezaDaCategoria.Despesa)).Sucesso.Should().BeFalse("o grupo é obrigatório");

        // O plano inicial carrega uma vez; rodar de novo não duplica.
        var primeira = await cadastros.CriarPlanoInicialAsync();
        primeira.Valor.Should().BeGreaterThan(0);
        (await cadastros.CriarPlanoInicialAsync()).Valor.Should().Be(0, "já carregado: nada muda");
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Select(r => r.Acao).ToListAsync();
        trilha.Should().Contain(["plano.inicial", "categoria.grupo-criado", "categoria.criada"]);

        // Só quem configura o financeiro carrega o plano.
        a.Usuario.Entrar("Joana Recepção", [CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Ver]);
        (await cadastros.CriarPlanoInicialAsync()).Sucesso.Should().BeFalse();
        (await cadastros.CriarCategoriaNoGrupoAsync("Ocupação", "Luz", NaturezaDaCategoria.Despesa)).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Codigo_de_categoria_e_de_centro_de_custo_e_gerado_quando_vem_vazio()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var cadastros = a.Servico<IServicoDeCadastrosFinanceiros>();
        var grupo7 = await a.CategoriaAsync("7");
        var filha = await cadastros.CriarCategoriaAsync(new DadosDaCategoria("", "Esterilização terceirizada", NaturezaDaCategoria.Despesa, grupo7, true));
        filha.Sucesso.Should().BeTrue(filha.Mensagem);
        var raiz = await a.Servico<IServicoDeCadastrosFinanceiros>().CriarCategoriaAsync(new DadosDaCategoria("  ", "Investimentos", NaturezaDaCategoria.Despesa, null, false));
        var plano = await a.Servico<IServicoDeCadastrosFinanceiros>().ListarPlanoDeContasAsync();
        plano.Single(c => c.Id == filha.Valor).Codigo.Should().Be("7.05");
        plano.Single(c => c.Id == raiz.Valor).Codigo.Should().Be("10");

        var c1 = await a.Servico<IServicoDeCadastrosFinanceiros>().CriarCentroDeCustoAsync(new DadosDoCentroDeCusto("", "Unidade Centro"));
        var c2 = await a.Servico<IServicoDeCadastrosFinanceiros>().CriarCentroDeCustoAsync(new DadosDoCentroDeCusto("", "Unidade Norte"));
        (await a.Servico<IServicoDeCadastrosFinanceiros>().AlterarCentroDeCustoAsync(c1.Valor, new DadosDoCentroDeCusto("", "Unidade Central"))).Sucesso.Should().BeTrue();
        var centros = await a.Servico<IServicoDeCadastrosFinanceiros>().ListarCentrosDeCustoAsync();
        centros.Select(c => (c.Codigo, c.Nome)).Should().Equal(("CC01", "Unidade Central"), ("CC02", "Unidade Norte"));
        c2.Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Confirmar_e_lembrar_no_par_aprende_regra_e_a_vista_sem_contraparte_vai_para_sem_identificacao()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var adquirente = await a.ContraparteAsync("Adquirente Exemplo", TipoDeContraparte.Outro);
        var vendas = await a.CategoriaAsync("1.01");
        var ids = new List<Guid>();
        foreach (var valor in new[] { 400m, 813.40m })
        {
            ids.Add((await a.Servico<IServicoDeMovimentos>().LancarAVistaAsync(new LancamentoAVista(NaturezaDoTitulo.Receber, adquirente, "Venda no cartão", vendas, banco, new DateOnly(2026, 11, 8), valor))).Valor);
        }

        var previa = await a.Servico<IServicoDeConciliacao>().LerExtratoAsync(banco, Arquivo("2026-11-10;1213.40;CRED MAQUININHA 08/11;M1\n2026-11-11;80.00;RENDIMENTO APLICACAO;R1\n"), "x.ofx", FormatoDeExtrato.Ofx);
        await a.Servico<IServicoDeConciliacao>().ConfirmarImportacaoAsync(banco, previa.Valor!.ChaveDoArquivo, "x.ofx", FormatoDeExtrato.Ofx);
        var linhas = (await a.Servico<IServicoDeConciliacao>().ObterAsync(banco))!.Linhas;
        var maquininha = linhas.Single(l => l.Descricao.StartsWith("CRED", StringComparison.Ordinal));
        (await a.Servico<IServicoDeConciliacao>().ConfirmarParELembrarAsync(maquininha.LinhaId, ids)).Sucesso.Should().BeTrue();
        var regra = (await a.Servico<IServicoDeConciliacao>().ListarRegrasAsync(banco)).Single();
        regra.Padrao.Should().Be("CRED MAQUININHA");
        regra.Categoria.Should().Be("Consultas particulares");
        regra.Contraparte.Should().Be("Adquirente Exemplo");

        var rendimento = linhas.Single(l => l.Descricao.StartsWith("RENDIMENTO", StringComparison.Ordinal));
        var lancado = await a.Servico<IServicoDeConciliacao>().LancarAPartirDaLinhaAsync(new LancamentoDaLinha(rendimento.LinhaId, ComoLancarALinha.AVista, CategoriaId: await a.CategoriaAsync("2.04")));
        lancado.Sucesso.Should().BeTrue(lancado.Mensagem);
        var titulo = await a.Banco().Set<Titulo>().SingleAsync(t => t.Origem == OrigemDoTitulo.Conciliacao);
        var semId = await a.Banco().Set<Contraparte>().SingleAsync(c => c.Id == titulo.ContraparteId);
        semId.Nome.Should().Be(ServicoDeConciliacao.NomeDaContraparteSemIdentificacao);
        semId.Tipo.Should().Be(TipoDeContraparte.Outro);
        (await a.Servico<IServicoDeConciliacao>().ListarRegrasAsync(banco)).Single(r => r.Padrao == "RENDIMENTO APLICACAO").Contraparte.Should().BeNull("o cadastro sem identificação não vira sugestão");
        var semCategoria = await a.Servico<IServicoDeConciliacao>().LancarAPartirDaLinhaAsync(new LancamentoDaLinha(maquininha.LinhaId, ComoLancarALinha.AVista));
        semCategoria.Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Feriado_local_entra_no_calendario_bancario_e_sai_quando_removido()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var servico = a.Servico<IServicoDeFeriadosLocais>();
        var incluido = await servico.IncluirAsync(new DadosDoFeriadoLocal(new DateOnly(2026, 11, 25), "Aniversário da cidade fictícia"));
        incluido.Sucesso.Should().BeTrue(incluido.Mensagem);
        (await a.Servico<IServicoDeFeriadosLocais>().IncluirAsync(new DadosDoFeriadoLocal(new DateOnly(2026, 11, 25), "Outro"))).Campo.Should().Be("data");
        (await a.Servico<IServicoDeFeriadosLocais>().IncluirAsync(new DadosDoFeriadoLocal(new DateOnly(2026, 11, 28), "Sábado"))).Mensagem.Should().Contain("fim de semana");
        a.Usuario.EntrarComoFinanceiro();
        (await a.Servico<IServicoDeFeriadosLocais>().IncluirAsync(new DadosDoFeriadoLocal(new DateOnly(2026, 12, 8), "Padroeira"))).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeFeriadosLocais>().ListarAsync(2026)).Should().ContainSingle(f => f.Nome == "Aniversário da cidade fictícia" && f.Abrangencia == AbrangenciaDoFeriado.Municipal);

        // Como a frente de integrações vai ligar: IFeriadosLocais do calendário lendo esta porta.
        var leitura = a.Servico<IFeriadosLocaisCadastrados>();
        var calendario = new CalendarioBancario(new FeriadosLocaisDoCadastroDeTeste(leitura));
        calendario.ProximoDiaUtil(new DateOnly(2026, 11, 25)).Should().Be(new DateOnly(2026, 11, 26));

        (await a.Servico<IServicoDeFeriadosLocais>().RemoverAsync(incluido.Valor)).Sucesso.Should().BeTrue();
        leitura.DoAno(2026).Should().BeEmpty();
        new CalendarioBancario(new FeriadosLocaisDoCadastroDeTeste(leitura)).ProximoDiaUtil(new DateOnly(2026, 11, 25)).Should().Be(new DateOnly(2026, 11, 25));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao.StartsWith("feriado."))).Should().Be(2);
    }

    /// <summary>O adaptador de uma linha que a frente de integrações liga em produção.</summary>
    private sealed class FeriadosLocaisDoCadastroDeTeste(IFeriadosLocaisCadastrados cadastro) : IFeriadosLocais
    {
        public IReadOnlyList<Feriado> DoAno(int ano) => cadastro.DoAno(ano);
    }
}

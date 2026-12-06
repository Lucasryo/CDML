using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Assistente;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Integracoes.Assistente;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Telas.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Assistente;

/// <summary>
/// v115, a regra do assistente da consulta (<see cref="ConducaoDoAssistente"/>), sem banco: quem pode (padrão desligado), o que sai do
/// servidor (só pseudonimizado; nenhum identificador do paciente), a trilha antes do envio sem conteúdo clínico, a resposta reidratada
/// como proposta e as falhas que deixam o rascunho intacto. Dados fictícios.
/// </summary>
public class ConducaoDoAssistenteTests
{
    private const string Nome = "Maria Aparecida Souza Teste";
    private static readonly Guid PacienteId = Guid.NewGuid();
    private static readonly Guid AtendimentoId = Guid.NewGuid();

    private static readonly IdentificadoresDoPaciente Ficha = new([Nome], ["123.456.789-09"], ["(11) 98765-4321"], ["maria.teste@exemplo.com"],
        ["Rua das Acácias Fictícias, 100"], new DateOnly(1980, 3, 15));

    private const string Rascunho =
        "Maria Aparecida Souza Teste, CPF 123.456.789-09, nascida em 15/03/1980, fone (11) 98765-4321, e-mail maria.teste@exemplo.com, " +
        "mora na Rua das Acácias Fictícias, 100. Carteira 0012345678901. Dor de garganta há 2 dias. PA 120x80 mmHg. Orofaringe hiperemiada. " +
        "Conduta: prescrevo dipirona 500 mg. Retorno em 7 dias.";

    private readonly List<(string Acao, Guid Id, string Resumo)> _trilha = [];
    private readonly AssistenteFalso _falso = new();
    private bool _podeEditar = true;

    private FontesDoAssistente Fontes() => new(
        (_, _) => Task.FromResult<AtendimentoNaTela?>(Atendimento()),
        (_, _) => Task.FromResult(Ficha),
        (_, _) => Task.FromResult<IReadOnlyList<AlergiaOuProblemaNaTela>>(
        [
            Problema(TipoDeProblema.Alergia, "Dipirona", SituacaoDoProblema.Ativo),
            Problema(TipoDeProblema.Problema, "Hipertensão arterial", SituacaoDoProblema.Ativo),
            Problema(TipoDeProblema.Alergia, "Penicilina", SituacaoDoProblema.RegistradoPorEngano),
        ]),
        (acao, id, resumo, _) =>
        {
            _trilha.Add((acao, id, resumo));
            return Task.CompletedTask;
        });

    private AtendimentoNaTela Atendimento() => new(AtendimentoId, Guid.NewGuid(), PacienteId, Nome, 46, "Dra. Ana Exemplo", new DateOnly(2026, 12, 6), "Consulta",
        true, null, SituacaoDoAtendimentoClinico.EmAtendimento, null, null, null, null, null, SinaisVitais.Nenhum, null, null, null, [],
        [new PrescricaoNaTela(Guid.NewGuid(), ["Dipirona 500 mg, 1 comprimido de 6/6 h"], null, "Dra. Ana Exemplo", DateTimeOffset.UnixEpoch)], [], [], [], _podeEditar);

    private static AlergiaOuProblemaNaTela Problema(TipoDeProblema tipo, string descricao, SituacaoDoProblema situacao) =>
        new(Guid.NewGuid(), tipo, descricao, null, situacao, "Dra. Ana Exemplo", DateTimeOffset.UnixEpoch, null, null, null);

    private static IEnumerable<string> TudoQueSaiu(PedidoAoAssistente p) => [p.Rascunho, .. p.Alergias, .. p.Problemas, .. p.Medicamentos];

    [Fact]
    public async Task Organizar_em_SOAP_manda_so_o_texto_pseudonimizado_e_devolve_a_proposta_com_os_dados_de_volta()
    {
        var r = await ConducaoDoAssistente.ProporAsync(Fontes(), _falso, new PedidoDoAssistenteNaTela(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, Rascunho), default);

        var saiu = string.Join("\n", TudoQueSaiu(_falso.UltimoPedido!));
        foreach (var identificador in new[] { "Maria", "Souza", "Teste", "123.456.789-09", "98765-4321", "maria.teste@exemplo.com", "Acácias", "15/03/1980",
                     "0012345678901", PacienteId.ToString(), AtendimentoId.ToString(), "Ana Exemplo" })
        {
            saiu.Should().NotContain(identificador, "nada que identifique o paciente sai do servidor");
        }

        saiu.Should().Contain("Dor de garganta há 2 dias").And.Contain("PA 120x80 mmHg").And.Contain("[NOME_1]").And.Contain("[CPF_1]");
        r.Ok.Should().BeTrue();
        r.Soap!.Subjetivo.Should().Contain(Nome, "a resposta volta reidratada, aqui dentro");
        r.Texto.Should().StartWith("S: ").And.Contain("\nO: ").And.Contain("\nA: ").And.Contain("\nP: ").And.Contain("Orofaringe hiperemiada");
        r.Texto.Should().NotContain("[NOME_").And.NotContain("[CPF_");
    }

    [Fact]
    public async Task Pontos_de_atencao_levam_as_alergias_e_os_problemas_ativos_e_os_itens_da_receita_sem_identificar_ninguem()
    {
        var r = await ConducaoDoAssistente.ProporAsync(Fontes(), _falso, new PedidoDoAssistenteNaTela(AtendimentoId, CasoDoAssistente.PontosDeAtencao, Rascunho), default);

        var pedido = _falso.UltimoPedido!;
        pedido.Alergias.Should().Equal("Dipirona");
        pedido.Problemas.Should().Equal("Hipertensão arterial");
        pedido.Medicamentos.Should().Equal("Dipirona 500 mg, 1 comprimido de 6/6 h");
        string.Join("\n", TudoQueSaiu(pedido)).Should().NotContain("Maria").And.NotContain("123.456.789-09");
        r.Ok.Should().BeTrue();
        r.Pontos.Should().Contain(p => p.Tipo == "alergia" && p.Texto.Contains("Dipirona"));
        r.Texto.Should().StartWith("Pontos de atenção:\n- ");
    }

    [Fact]
    public async Task A_trilha_grava_antes_do_envio_com_o_caso_e_o_tamanho_e_nunca_o_conteudo_clinico()
    {
        await ConducaoDoAssistente.ProporAsync(Fontes(), _falso, new PedidoDoAssistenteNaTela(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, Rascunho), default);

        var (acao, id, resumo) = _trilha.Should().ContainSingle().Subject;
        acao.Should().Be("assistente.enviado");
        id.Should().Be(AtendimentoId);
        resumo.Should().Contain("Organizar em SOAP").And.Contain($"{Rascunho.Length} caracteres").And.Contain("Assistente de demonstração");
        resumo.Should().NotContain("garganta").And.NotContain("Maria").And.NotContain("dipirona").And.NotContain("(s)");

        var (acaoDaDecisao, resumoDaDecisao) = ConducaoDoAssistente.Trilha(new DecisaoSobreAProposta(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, DecisaoDoMedico.Editou, 321));
        acaoDaDecisao.Should().Be("assistente.editado");
        resumoDaDecisao.Should().Be("Assistente da consulta: proposta de Organizar em SOAP editada e usada (321 caracteres)");
        ConducaoDoAssistente.Trilha(new DecisaoSobreAProposta(AtendimentoId, CasoDoAssistente.PontosDeAtencao, DecisaoDoMedico.Descartou, 0)).Acao.Should().Be("assistente.descartado");
    }

    [Fact]
    public async Task A_trilha_que_falha_impede_o_envio()
    {
        var fontes = Fontes() with { Auditar = (_, _, _, _) => throw new InvalidOperationException("banco fora") };
        var acao = () => ConducaoDoAssistente.ProporAsync(fontes, _falso, new PedidoDoAssistenteNaTela(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, "Dor lombar."), default);
        await acao.Should().ThrowAsync<InvalidOperationException>();
        _falso.Pedidos.Should().Be(0, "sem a trilha gravada, nada sai do servidor");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Rascunho_vazio_nao_sai_e_diz_o_que_fazer(string rascunho)
    {
        var r = await ConducaoDoAssistente.ProporAsync(Fontes(), _falso, new PedidoDoAssistenteNaTela(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, rascunho), default);
        r.Desfecho.Should().Be(DesfechoExterno.Recusado);
        r.Mensagem.Should().StartWith("Escreva ou dite a evolução primeiro");
        _falso.Pedidos.Should().Be(0);
        _trilha.Should().BeEmpty();
    }

    [Fact]
    public async Task Rascunho_longo_demais_e_atendimento_alheio_ou_finalizado_nao_saem()
    {
        var longo = await ConducaoDoAssistente.ProporAsync(Fontes(), _falso,
            new PedidoDoAssistenteNaTela(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, new string('a', ConducaoDoAssistente.TamanhoMaximo + 1)), default);
        longo.Desfecho.Should().Be(DesfechoExterno.Recusado);
        longo.Mensagem.Should().Contain("8.000 caracteres");

        _podeEditar = false;
        var alheio = await ConducaoDoAssistente.ProporAsync(Fontes(), _falso, new PedidoDoAssistenteNaTela(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, "Dor."), default);
        alheio.Desfecho.Should().Be(DesfechoExterno.Recusado);
        _falso.Pedidos.Should().Be(0);
    }

    [Fact]
    public async Task Adaptador_que_falha_vira_nao_sei_e_a_frase_diz_que_o_texto_esta_intacto()
    {
        var quebra = Dubles.Criar<IAssistenteClinico>((m, _) => m.Name switch
        {
            "get_Configurado" => true,
            "get_Fornecedor" => "Quebrado",
            _ => throw new HttpRequestException("rede caiu"),
        });
        var r = await ConducaoDoAssistente.ProporAsync(Fontes(), quebra, new PedidoDoAssistenteNaTela(AtendimentoId, CasoDoAssistente.OrganizarEmSoap, "Dor lombar."), default);
        r.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        r.Mensagem.Should().Contain("Seu texto está intacto");
        r.Texto.Should().BeNull();
    }

    [Fact]
    public async Task O_assistente_nasce_desligado_e_so_aparece_com_recurso_permissao_adaptador_e_prontuario()
    {
        CatalogoDeRecursos.Todos.Single(d => d.Chave == RecursosDoAssistente.AssistenteDaConsulta).LigadoPorPadrao.Should().BeFalse("só liga com a decisão da direção");

        var medica = new UsuarioFalso("Dra. Ana Exemplo", [PermissoesDoAssistente.Usar]);
        var ligado = Recursos(true);
        Task<bool> Le(CancellationToken _) => Task.FromResult(true);

        (await ConducaoDoAssistente.DisponivelAsync(_falso, medica, ligado, Le, default)).Should().BeTrue();
        (await ConducaoDoAssistente.DisponivelAsync(_falso, medica, Recursos(false), Le, default)).Should().BeFalse("recurso desligado");
        (await ConducaoDoAssistente.DisponivelAsync(_falso, medica, null, Le, default)).Should().BeFalse("sem o serviço de recursos, na dúvida, desligado");
        (await ConducaoDoAssistente.DisponivelAsync(_falso, medica, Recursos(null), Le, default)).Should().BeFalse("a leitura do recurso que falha desliga");
        (await ConducaoDoAssistente.DisponivelAsync(new AssistenteDesligado(), medica, ligado, Le, default)).Should().BeFalse("adaptador desligado (o padrão)");
        (await ConducaoDoAssistente.DisponivelAsync(null, medica, ligado, Le, default)).Should().BeFalse();
        (await ConducaoDoAssistente.DisponivelAsync(_falso, new UsuarioFalso("Joana Recepção", []), ligado, Le, default)).Should().BeFalse("sem a permissão");
        (await ConducaoDoAssistente.DisponivelAsync(_falso, medica, ligado, _ => Task.FromResult(false), default)).Should().BeFalse("quem não lê o prontuário");
    }

    /// <summary>O serviço de recursos com a resposta escolhida; nulo: a leitura falha.</summary>
    private static IServicoDeRecursos Recursos(bool? ligado) => Dubles.Criar<IServicoDeRecursos>((m, _) => m.Name == nameof(IServicoDeRecursos.EstaLigadoAsync)
        ? ligado is { } l ? Task.FromResult(l) : throw new InvalidOperationException("banco fora")
        : throw new NotSupportedException(m.Name));
}

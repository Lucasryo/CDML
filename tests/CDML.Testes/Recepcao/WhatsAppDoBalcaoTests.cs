using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Relacionamento;
using CDML.Dominio.Crm;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v100 (dono, 01/12/2026): os dois links wa.me da Recepção do dia ("Enviar confirmação" e "Confirmar presença"). O número vai só com
/// dígitos e 55; o texto sai codificado e preenchido (nenhuma chave {{…}}), sem dado clínico (o nome do tipo de atendimento nunca
/// entra: só "consulta" ou "retorno"); sem celular válido, não há link. Dados fictícios.
/// </summary>
public class WhatsAppDoBalcaoTests
{
    private static readonly TextosDoBalcao Clinica = new("Clínica Exemplo", "Rua Exemplo, 100, Centro");

    private static AgendamentoNaTela Horario(string? telefone = "(11) 98765-4321", TipoDeAgendamento tipo = TipoDeAgendamento.Consulta) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Maria Fictícia Souza", telefone, Guid.NewGuid(), "Dra. Ana Exemplo", new DateOnly(2026, 12, 2), new TimeOnly(9, 30),
            new TimeOnly(10, 0), tipo, null, null, false, SituacaoDoAgendamento.Agendado, null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null,
            null, null, 0);

    [Fact]
    public void O_link_vai_ao_celular_do_paciente_so_com_digitos_e_55_e_o_texto_codificado()
    {
        var link = WhatsAppDoBalcao.Link(MensagemDoBalcao.Aviso, Horario(), Clinica);
        link.Should().StartWith("https://wa.me/5511987654321?text=");
        var texto = Uri.UnescapeDataString(link!["https://wa.me/5511987654321?text=".Length..]);
        texto.Should().Be("Olá, Maria! Seu horário de consulta na Clínica Exemplo está marcado para quarta-feira, 02/12, às 09:30, com Dra. Ana Exemplo. "
            + "Endereço: Rua Exemplo, 100, Centro. Se não puder vir, responda esta mensagem para remarcar.");
        link.Should().NotContain(" ").And.NotContain("\n", "o texto vai codificado");
    }

    [Fact]
    public void O_pedido_de_confirmacao_pede_SIM_ou_NAO()
    {
        WhatsAppDoBalcao.Texto(MensagemDoBalcao.PedidoDeConfirmacao, Horario(tipo: TipoDeAgendamento.Retorno), Clinica)
            .Should().Be("Olá, Maria! Você confirma seu horário de retorno na Clínica Exemplo em quarta-feira, 02/12, às 09:30, com Dra. Ana Exemplo? Responda SIM para confirmar ou NÃO para remarcar.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("(11) 3333-4444")]
    [InlineData("123")]
    public void Sem_celular_valido_nao_ha_link(string? telefone)
    {
        WhatsAppDoBalcao.TemCelular(telefone).Should().BeFalse();
        WhatsAppDoBalcao.Link(MensagemDoBalcao.Aviso, Horario(telefone), Clinica).Should().BeNull("nunca um wa.me sem número");
    }

    [Fact]
    public void O_texto_da_clinica_vale_preenchido_e_nenhuma_chave_aparece()
    {
        var textos = Clinica with { Aviso = "Oi, {{primeiro_nome}}! {{atendimento}} {{data}} {{hora}} com {{profissional}}. {{variavel_que_nao_existe}}Até lá." };
        var texto = WhatsAppDoBalcao.Texto(MensagemDoBalcao.Aviso, Horario(), textos);
        texto.Should().Be("Oi, Maria! consulta quarta-feira, 02/12 09:30 com Dra. Ana Exemplo.Até lá.");
        texto.Should().NotContain("{{").And.NotContain("}}");
    }

    [Fact]
    public void Sem_endereco_configurado_a_frase_do_endereco_sai_inteira()
    {
        var texto = WhatsAppDoBalcao.Texto(MensagemDoBalcao.Aviso, Horario(), new TextosDoBalcao("Clínica Exemplo", null));
        texto.Should().NotContain("Endereço").And.Contain("com Dra. Ana Exemplo. Se não puder vir");
    }

    [Fact]
    public void A_trilha_reconhece_as_duas_mensagens_e_so_elas()
    {
        WhatsAppDoBalcao.DaObservacao(WhatsAppDoBalcao.Observacao(MensagemDoBalcao.Aviso)).Should().Be(MensagemDoBalcao.Aviso);
        WhatsAppDoBalcao.DaObservacao(WhatsAppDoBalcao.Observacao(MensagemDoBalcao.PedidoDeConfirmacao)).Should().Be(MensagemDoBalcao.PedidoDeConfirmacao);
        WhatsAppDoBalcao.DaObservacao("Liguei e não atendeu").Should().BeNull();
    }

    [Fact]
    public void So_os_textos_do_balcao_aceitam_endereco_e_atendimento()
    {
        var autor = new CDML.Dominio.Financeiro.Autor(null, "Gerente Exemplo");
        var agora = DateTimeOffset.UnixEpoch;
        ModeloDeWhatsAppDoCrm.Criar("aviso_do_balcao", "pt_BR", CategoriaDoModeloDoCrm.Utilidade, FinalidadeDoModeloDoCrm.AvisoPeloBalcao,
            "Sua {{atendimento}} em {{endereco}}", null, autor, agora).Corpo.Should().Contain("{{endereco}}");
        FluentActions.Invoking(() => ModeloDeWhatsAppDoCrm.Criar("retorno_x", "pt_BR", CategoriaDoModeloDoCrm.Marketing, FinalidadeDoModeloDoCrm.Retorno,
            "Venha em {{endereco}}", null, autor, agora)).Should().Throw<CDML.Dominio.Financeiro.RegraVioladaException>("o modelo da Meta não sabe preencher o endereço");
    }

    /// <summary>Revisão da Qualidade do 33fa088b: a especialidade do profissional ("(Ginecologia)") nunca vai na mensagem.</summary>
    [Theory]
    [InlineData("Dra. Diana Fictícia (Ginecologia)", "Dra. Diana Fictícia")]
    [InlineData("Dr. Exemplo (Psiquiatria) ", "Dr. Exemplo")]
    [InlineData("Dra. Ana Exemplo", "Dra. Ana Exemplo")]
    public void A_especialidade_do_profissional_nao_vai_na_mensagem(string profissional, string esperado)
    {
        WhatsAppDoBalcao.ProfissionalSemEspecialidade(profissional).Should().Be(esperado);
        var a = Horario() with { Profissional = profissional };
        foreach (var m in new[] { MensagemDoBalcao.Aviso, MensagemDoBalcao.PedidoDeConfirmacao })
        {
            WhatsAppDoBalcao.Texto(m, a, Clinica).Should().Contain($"com {esperado}").And.NotContain("(");
        }
    }
}

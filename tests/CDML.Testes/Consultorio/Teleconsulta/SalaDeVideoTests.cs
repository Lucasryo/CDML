using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Integracoes.Teleconsulta;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Consultorio.Teleconsulta;

/// <summary>
/// v115, a porta da sala de vídeo e os adaptadores: o Jitsi da clínica (nome de sala aleatório, sem dado de ninguém; token só da
/// sala e até o fim do horário; o serviço público recusado sem decisão da direção) e o link externo (o link colado, só https).
/// Nenhum adaptador chama a rede. Endereços e chaves fictícios.
/// </summary>
public class SalaDeVideoTests
{
    private const string Servidor = "https://video.clinica.exemplo";
    private const string Chave = "chave-de-teste-ficticia-com-32-letras!";
    private static readonly DateTimeOffset Fim = new(2026, 11, 12, 15, 30, 0, TimeSpan.FromHours(-3));

    private static SalaNoJitsi Jitsi(string? endereco = Servidor, string? appId = null, string? segredo = null, bool publicoAprovado = false, bool semTokenAprovado = false) =>
        new(new OpcoesDaTeleconsulta
        {
            Adaptador = "jitsi",
            Jitsi = new OpcoesDoJitsi { Endereco = endereco, AppId = appId, Segredo = segredo, ServicoPublicoAprovadoPelaDirecao = publicoAprovado,
                SemTokenAprovadoPelaDirecao = semTokenAprovado },
        }, new RelogioFalso(new DateOnly(2026, 11, 12)));

    private static PedidoDaSala Pedido(string? sala = null, string? link = null) => new(Guid.NewGuid(), sala, link, "Dra. Ana Exemplo", Fim);

    [Fact]
    public async Task O_nome_da_sala_e_aleatorio_nao_se_repete_e_nao_leva_nada_do_horario()
    {
        var pedido = Pedido();
        var r = await Jitsi(semTokenAprovado: true).AbrirAsync(pedido);
        r.Resposta.Should().Be(RespostaDaSalaDeVideo.Pronta);
        var sala = r.Sala!;
        sala.Sala.Should().MatchRegex("^[a-z2-7]{26}$", "128 bits do gerador criptográfico, em base32");
        SalaNoJitsi.NomeValido(sala.Sala).Should().BeTrue();
        sala.Sala.Should().NotContain(pedido.AgendamentoId.ToString("N")[..8]).And.NotContainEquivalentOf("ana").And.NotContain("2026");
        sala.LinkDoMedico.AbsoluteUri.Should().StartWith($"{Servidor}/{sala.Sala}").And.NotContain(pedido.AgendamentoId.ToString());
        sala.LinkDoPaciente.AbsoluteUri.Should().StartWith($"{Servidor}/{sala.Sala}");
        Uri.UnescapeDataString(sala.LinkDoPaciente.Fragment).Should().Be("#userInfo.displayName=\"Paciente\"", "o paciente entra como \"Paciente\": nenhum nome dele vai ao servidor");
        Uri.UnescapeDataString(sala.LinkDoMedico.Fragment).Should().Be("#userInfo.displayName=\"Dra. Ana Exemplo\"");
        sala.LinkDoMedico.Query.Should().BeEmpty("sem token configurado, o link não leva token");

        var nomes = Enumerable.Range(0, 200).Select(_ => SalaNoJitsi.NovoNome()).ToList();
        nomes.Should().OnlyHaveUniqueItems().And.OnlyContain(n => SalaNoJitsi.NomeValido(n));

        var mesma = await Jitsi(semTokenAprovado: true).AbrirAsync(Pedido(sala.Sala));
        mesma.Sala!.Sala.Should().Be(sala.Sala, "o outro lado entra na mesma sala");
        var torta = await Jitsi(semTokenAprovado: true).AbrirAsync(Pedido("Sala-Do-Paciente-Fulano"));
        torta.Sala!.Sala.Should().NotBe("Sala-Do-Paciente-Fulano", "sala que não é do formato do adaptador nunca é reaproveitada");
    }

    [Fact]
    public async Task Com_token_cada_link_leva_um_JWT_so_da_sala_ate_o_fim_e_so_o_medico_modera()
    {
        var r = await Jitsi(appId: "cdml-exemplo", segredo: Chave).AbrirAsync(Pedido());
        var sala = r.Sala!;
        (string Corpo, bool Assinado) Ler(Uri link)
        {
            var jwt = link.Query["?jwt=".Length..];
            var partes = jwt.Split('.');
            partes.Should().HaveCount(3);
            var assinatura = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Chave), Encoding.ASCII.GetBytes(partes[0] + "." + partes[1]));
            var esperada = Convert.ToBase64String(assinatura).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return (Encoding.UTF8.GetString(Convert.FromBase64String(Base64(partes[1]))), esperada == partes[2]);
        }

        var (corpoMedico, assinadoMedico) = Ler(sala.LinkDoMedico);
        var (corpoPaciente, assinadoPaciente) = Ler(sala.LinkDoPaciente);
        (assinadoMedico, assinadoPaciente).Should().Be((true, true));
        using var medico = JsonDocument.Parse(corpoMedico);
        using var paciente = JsonDocument.Parse(corpoPaciente);
        var m = medico.RootElement;
        (m.GetProperty("iss").GetString(), m.GetProperty("aud").GetString(), m.GetProperty("sub").GetString(), m.GetProperty("room").GetString())
            .Should().Be(("cdml-exemplo", "jitsi", "video.clinica.exemplo", sala.Sala));
        m.GetProperty("exp").GetInt64().Should().Be(Fim.ToUnixTimeSeconds(), "o token vence com o horário");
        m.GetProperty("context").GetProperty("user").GetProperty("moderator").GetBoolean().Should().BeTrue();
        paciente.RootElement.GetProperty("context").GetProperty("user").GetProperty("moderator").GetBoolean().Should().BeFalse();
        paciente.RootElement.GetProperty("context").GetProperty("user").GetProperty("name").GetString().Should().Be("Paciente");
        corpoMedico.Should().NotContain(Chave);
    }

    [Fact]
    public async Task O_token_do_paciente_vence_no_prazo_dele_e_o_do_medico_no_fim_do_horario()
    {
        // v115, revisão: o link do paciente valia até o fim do horário; o encaminhado abria a sala por todo esse tempo.
        var prazoDoPaciente = Fim.AddMinutes(-75);
        var r = await Jitsi(appId: "cdml-exemplo", segredo: Chave).AbrirAsync(Pedido() with { PacienteValidoAte = prazoDoPaciente });
        static long Exp(Uri link)
        {
            using var corpo = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(Base64(link.Query["?jwt=".Length..].Split('.')[1]))));
            return corpo.RootElement.GetProperty("exp").GetInt64();
        }

        (Exp(r.Sala!.LinkDoMedico), Exp(r.Sala.LinkDoPaciente)).Should().Be((Fim.ToUnixTimeSeconds(), prazoDoPaciente.ToUnixTimeSeconds()));
    }

    private static string Base64(string url)
    {
        var s = url.Replace('-', '+').Replace('_', '/');
        return s + new string('=', (4 - (s.Length % 4)) % 4);
    }

    [Theory]
    [InlineData(null, "Falta o endereço")]
    [InlineData("http://video.clinica.exemplo", "https://")]
    [InlineData("https://meet.jit.si", "decisão da direção")]
    [InlineData("https://sala.8x8.vc", "decisão da direção")]
    public async Task Sem_endereco_sem_https_ou_no_servico_publico_sem_decisao_a_sala_e_recusada(string? endereco, string trecho)
    {
        var sala = Jitsi(endereco);
        sala.Configurada.Should().BeFalse();
        sala.Pendencia.Should().Contain(trecho);
        var r = await sala.AbrirAsync(Pedido());
        r.Resposta.Should().Be(RespostaDaSalaDeVideo.Recusada);
        r.Sala.Should().BeNull();
        r.Motivo.Should().Be(sala.Pendencia);
    }

    [Fact]
    public async Task O_servico_publico_so_com_a_decisao_registrada_e_o_token_pela_metade_e_recusado()
    {
        Jitsi("https://meet.jit.si", publicoAprovado: true).Configurada.Should().BeTrue("a direção decidiu e registrou");
        var metade = Jitsi(appId: "cdml-exemplo");
        metade.Configurada.Should().BeFalse();
        metade.Pendencia.Should().Contain("pela metade").And.NotContain(Chave);
        (await metade.AbrirAsync(Pedido())).Resposta.Should().Be(RespostaDaSalaDeVideo.Recusada);
        Jitsi(appId: null, segredo: Chave).Pendencia.Should().NotContain(Chave, "a chave nunca vai para a frase");
    }

    [Fact]
    public async Task Sem_token_ou_com_chave_curta_a_sala_e_recusada_salvo_decisao_da_direcao()
    {
        var semToken = Jitsi();
        (semToken.Configurada, semToken.Pendencia).Should().Be((false, SalaNoJitsi.SemToken), "sem token, quem descobre o nome da sala entra");
        (await semToken.AbrirAsync(Pedido())).Should().Be(ResultadoDaSala.Recusada(SalaNoJitsi.SemToken));

        var curta = Jitsi(appId: "cdml-exemplo", segredo: "chave-curta-ficticia");
        (curta.Configurada, curta.Pendencia).Should().Be((false, SalaNoJitsi.ChaveCurta));
        curta.Pendencia.Should().NotContain("chave-curta-ficticia");

        Jitsi(appId: "cdml-exemplo", segredo: Chave).Configurada.Should().BeTrue("32 bytes ou mais");
        Jitsi(semTokenAprovado: true).Configurada.Should().BeTrue("a direção decidiu usar sem token e registrou");
    }

    [Fact]
    public async Task O_link_externo_entrega_o_link_colado_e_recusa_sem_ele()
    {
        var sala = new SalaPorLinkExterno();
        (sala.Configurada, sala.PedeLinkExterno, sala.Pendencia).Should().Be((true, true, null));
        var r = await sala.AbrirAsync(Pedido(link: "https://video.ferramenta.exemplo/sala-abc"));
        r.Resposta.Should().Be(RespostaDaSalaDeVideo.Pronta);
        (r.Sala!.LinkDoMedico.AbsoluteUri, r.Sala.LinkDoPaciente.AbsoluteUri).Should().Be(("https://video.ferramenta.exemplo/sala-abc", "https://video.ferramenta.exemplo/sala-abc"));
        (await sala.AbrirAsync(Pedido())).Should().Be(ResultadoDaSala.Recusada(SalaPorLinkExterno.FraseSemLink));
        (await sala.AbrirAsync(Pedido(link: "http://video.ferramenta.exemplo/x"))).Resposta.Should().Be(RespostaDaSalaDeVideo.Recusada);
    }

    [Fact]
    public async Task Sem_configuracao_vale_a_sala_que_nao_chama_ninguem()
    {
        var sem = new SemSalaDeVideo();
        (sem.Configurada, sem.Adaptador).Should().Be((false, "nenhum"));
        (await sem.AbrirAsync(Pedido())).Should().Be(ResultadoDaSala.Recusada(SemSalaDeVideo.Frase));

        ServiceProvider Montar(params (string Chave, string Valor)[] valores)
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Chave, v.Valor))).Build();
            var s = new ServiceCollection();
            s.AddSingleton<CDML.Aplicacao.Portas.IRelogio>(new RelogioFalso(new DateOnly(2026, 11, 12)));
            s.AddTeleconsulta(config);
            CDML.Aplicacao.Consultorio.RegistroDoConsultorio.AddConsultorio(s);
            return s.BuildServiceProvider();
        }

        using (var padrao = Montar()) padrao.GetRequiredService<ISalaDeVideo>().Should().BeOfType<SemSalaDeVideo>("sem Teleconsulta__Adaptador, nenhuma sala");
        using (var jitsi = Montar(("Teleconsulta:Adaptador", "jitsi"), ("Teleconsulta:Jitsi:Endereco", Servidor), ("Teleconsulta:MinutosAntes", "15"),
            ("Teleconsulta:Jitsi:AppId", "cdml-exemplo"), ("Teleconsulta:Jitsi:Segredo", Chave)))
        {
            jitsi.GetRequiredService<ISalaDeVideo>().Should().BeOfType<SalaNoJitsi>().Which.Configurada.Should().BeTrue();
            jitsi.GetRequiredService<ConfiguracaoDaTeleconsulta>().MinutosAntesValendo.Should().Be(15);
        }

        using (var externo = Montar(("Teleconsulta:Adaptador", "link-externo"))) externo.GetRequiredService<ISalaDeVideo>().Should().BeOfType<SalaPorLinkExterno>();
        FluentActions.Invoking(() => Montar(("Teleconsulta:Adaptador", "outro"))).Should().Throw<InvalidOperationException>().WithMessage("*só aceita*");
    }
}

using System.Net;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;

namespace CDML.Aplicacao.Portal;

/// <summary>Como a senha provisória chegou ao paciente. A tela mostra a senha UMA vez, para a recepção imprimir ou ditar.</summary>
public enum EntregaDaSenha
{
    /// <summary>O paciente não tem e-mail no cadastro: só a folha de acesso impressa.</summary>
    SemEmail,

    /// <summary>O e-mail não está ligado neste servidor: só a folha de acesso impressa.</summary>
    EmailDesligado,

    /// <summary>O servidor de e-mail aceitou o envio.</summary>
    EmailEnviado,

    /// <summary>O servidor de e-mail recusou (o motivo vem na frase): entregue a folha impressa.</summary>
    EmailRecusado,

    /// <summary>Não se sabe se o e-mail saiu (rede, tempo esgotado). Não reenvia sozinho: entregue a folha impressa.</summary>
    EmailIncerto,
}

/// <param name="Senha">A senha provisória em texto. Existe só nesta resposta: o banco guarda o hash.</param>
public sealed record AcessoGerado(Guid PacienteId, string Paciente, string Usuario, string Senha, EntregaDaSenha Entrega, string? Email, string? FraseDaEntrega);

public sealed record SituacaoDoAcessoDoPaciente(bool Existe, string? Usuario, bool Ativo, bool TrocarSenhaNoProximoAcesso, DateTimeOffset? UltimaEntradaEm,
    DateTimeOffset? SenhaGeradaEm, bool Bloqueado);

public interface IServicoDeAcessoDoPaciente
{
    /// <summary>Cria o acesso do paciente ao portal (usuário e senha provisória) e manda por e-mail quando há e-mail. Um por paciente.</summary>
    Task<Resultado<AcessoGerado>> GerarAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Gera uma nova senha provisória para quem já tem acesso (esqueceu, bloqueou). O paciente troca no próximo acesso.</summary>
    Task<Resultado<AcessoGerado>> NovaSenhaAsync(Guid pacienteId, CancellationToken ct = default);

    Task<SituacaoDoAcessoDoPaciente> SituacaoAsync(Guid pacienteId, CancellationToken ct = default);
}

/// <summary>
/// O acesso do paciente ao portal (decisão do dono, 19/11/2026): nasce no cadastro, com usuário ligado ao e-mail ou ao nome e
/// senha provisória forte, trocada no primeiro acesso. O e-mail sai por um endereço "não responda" e diz que é automático; sem
/// e-mail (no cadastro ou no servidor), a recepção entrega a folha de acesso impressa. A senha nunca é guardada nem registrada
/// em texto: só o hash vai ao banco, e a trilha diz quem gerou e como foi entregue.
/// </summary>
public sealed class ServicoDeAcessoDoPaciente(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IHashDeSenha hash, IEnvioDeEmail email)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDeAcessoDoPaciente
{
    public Task<Resultado<AcessoGerado>> GerarAsync(Guid pacienteId, CancellationToken ct = default) =>
        GravarEEntregarAsync(pacienteId, novo: true, ct);

    public Task<Resultado<AcessoGerado>> NovaSenhaAsync(Guid pacienteId, CancellationToken ct = default) =>
        GravarEEntregarAsync(pacienteId, novo: false, ct);

    public async Task<SituacaoDoAcessoDoPaciente> SituacaoAsync(Guid pacienteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var a = (await Dados.ListarAsync(Dados.Ler<AcessoDoPaciente>().Where(x => x.PacienteId == pacienteId), ct).ConfigureAwait(false)).FirstOrDefault();
        return a is null
            ? new SituacaoDoAcessoDoPaciente(false, null, false, false, null, null, false)
            : new SituacaoDoAcessoDoPaciente(true, a.Usuario, a.Ativo, a.TrocarSenhaNoProximoAcesso, a.UltimaEntradaEm, a.SenhaGeradaEm, a.EstaBloqueado(Agora));
    }

    private async Task<Resultado<AcessoGerado>> GravarEEntregarAsync(Guid pacienteId, bool novo, CancellationToken ct)
    {
        var gravado = await ExecutarAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente),
                "Paciente não encontrado: recarregue a tela.", "paciente", ct).ConfigureAwait(false);
            var existente = (await Dados.ListarAsync(Dados.Consultar<AcessoDoPaciente>().Where(x => x.PacienteId == pacienteId), ct).ConfigureAwait(false))
                .FirstOrDefault();
            string senha;
            AcessoDoPaciente acesso;
            if (novo)
            {
                if (existente is not null)
                {
                    throw new RegraVioladaException(
                        $"{paciente.Nome} já tem acesso ao portal (usuário {existente.Usuario}). Para uma senha nova, use \"Gerar nova senha\".", "acesso");
                }

                var sugestao = RegrasDoAcessoDoPaciente.Sugerir(paciente.Nome, paciente.Email);
                var parecidos = await Dados.ListarAsync(Dados.Ler<AcessoDoPaciente>()
                    .Where(x => x.Usuario.StartsWith(PrefixoDaBusca(sugestao))).Select(x => x.Usuario), ct).ConfigureAwait(false);
                var nomeDeEntrada = RegrasDoAcessoDoPaciente.Livre(sugestao, parecidos);
                senha = RegrasDoAcessoDoPaciente.GerarSenha(nomeDeEntrada);
                acesso = AcessoDoPaciente.Criar(pacienteId, nomeDeEntrada, hash.Calcular(senha), Autor.Nome, Agora);
                Dados.Adicionar(acesso);
                Auditar("portal.acesso-gerado", nameof(AcessoDoPaciente), acesso.Id,
                    $"Acesso ao portal gerado para {paciente.Nome} (usuário {acesso.Usuario}); a senha provisória troca no primeiro acesso");
            }
            else
            {
                acesso = existente ?? throw new RegraVioladaException(
                    $"{paciente.Nome} ainda não tem acesso ao portal. Use \"Gerar acesso ao portal\".", "acesso");
                senha = RegrasDoAcessoDoPaciente.GerarSenha(acesso.Usuario);
                acesso.DefinirSenhaProvisoria(hash.Calcular(senha), Agora);
                Auditar("portal.nova-senha", nameof(AcessoDoPaciente), acesso.Id,
                    $"Nova senha provisória do portal para {paciente.Nome} (usuário {acesso.Usuario})");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return (Paciente: paciente.Nome, paciente.Email, acesso.Usuario, acesso.Id, acesso.CarimboDeSeguranca, Senha: senha);
        }, ct).ConfigureAwait(false);

        if (!gravado.Sucesso) return Resultado.Falha<AcessoGerado>(gravado);
        var g = gravado.Valor!;

        // O e-mail sai DEPOIS do salvamento: o acesso existe mesmo se o e-mail falhar, e a tela mostra a senha para a folha impressa.
        var (entrega, frase) = await EntregarPorEmailAsync(g.Paciente, g.Email, g.Usuario, g.Senha, $"portal-acesso:{g.Id:N}:{g.CarimboDeSeguranca:N}", ct)
            .ConfigureAwait(false);
        return Resultado.Ok(new AcessoGerado(pacienteId, g.Paciente, g.Usuario, g.Senha, entrega, g.Email, frase));
    }

    private static string PrefixoDaBusca(string sugestao)
    {
        var arroba = sugestao.IndexOf('@', StringComparison.Ordinal);
        return arroba < 0 ? sugestao : sugestao[..arroba];
    }

    private async Task<(EntregaDaSenha, string?)> EntregarPorEmailAsync(string paciente, string? para, string usuario, string senha, string chave, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(para)) return (EntregaDaSenha.SemEmail, "O cadastro não tem e-mail: entregue a folha de acesso impressa.");
        if (!email.Configurado) return (EntregaDaSenha.EmailDesligado, "O envio de e-mail não está ligado neste servidor: entregue a folha de acesso impressa.");

        var clinica = (await Dados.ListarAsync(Dados.Ler<ConfiguracaoDoFinanceiro>(), ct).ConfigureAwait(false)).FirstOrDefault()?.NomeDaClinica;
        var mensagem = MensagemDoAcesso(clinica, paciente, para, usuario, senha, chave);
        RespostaDeEmail r;
        try
        {
            r = await email.EnviarAsync(mensagem, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Falha do envio não desfaz o acesso: vira "não sei" e a folha impressa.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            r = new RespostaDeEmail(DesfechoExterno.NaoSeSabe, null, null);
        }

        return r.Desfecho switch
        {
            DesfechoExterno.Sucesso => (EntregaDaSenha.EmailEnviado, $"Enviado para {para}."),
            DesfechoExterno.Recusado => (EntregaDaSenha.EmailRecusado, $"O servidor de e-mail recusou o envio para {para}: entregue a folha de acesso impressa."),
            DesfechoExterno.NaoConfigurado => (EntregaDaSenha.EmailDesligado, "O envio de e-mail não está ligado neste servidor: entregue a folha de acesso impressa."),
            _ => (EntregaDaSenha.EmailIncerto, $"Não foi possível confirmar o envio para {para}. Não reenviamos sozinhos: entregue a folha de acesso impressa."),
        };
    }

    /// <summary>O e-mail do acesso: diz que é automático e que não deve ser respondido, com o usuário e a senha provisória.</summary>
    public static MensagemDeEmail MensagemDoAcesso(string? clinica, string paciente, string para, string usuario, string senha, string chave)
    {
        var nomeDaClinica = string.IsNullOrWhiteSpace(clinica) ? "a clínica" : clinica.Trim();
        var primeiroNome = paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? paciente;
        var assunto = $"Seu acesso ao portal do paciente · {nomeDaClinica}";
        var texto =
            $"Olá, {primeiroNome}.\n\n" +
            $"Seu acesso ao portal do paciente de {nomeDaClinica} foi criado.\n\n" +
            $"Usuário: {usuario}\nSenha provisória: {senha}\n\n" +
            "No primeiro acesso, o portal pede para você criar uma senha nova. Pelo portal você vê e marca consultas, baixa receitas, " +
            "atestados e recibos e paga por PIX.\n\n" +
            "Não reconhece este e-mail? Ignore-o e avise a recepção.\n\n" +
            "Este é um e-mail automático. Não responda: as respostas não são lidas.";
        static string H(string s) => WebUtility.HtmlEncode(s);
        var html =
            "<!doctype html><html lang=\"pt-BR\"><body style=\"margin:0;padding:24px;background:#ffffff;font-family:Arial,Helvetica,sans-serif;color:#1f2933\">" +
            "<div style=\"max-width:560px;margin:0 auto\">" +
            $"<p style=\"font-size:16px;line-height:24px\">Olá, {H(primeiroNome)}.</p>" +
            $"<p style=\"font-size:16px;line-height:24px\">Seu acesso ao portal do paciente de {H(nomeDaClinica)} foi criado.</p>" +
            "<table role=\"presentation\" style=\"border:1px solid #d9dee3;border-radius:16px;padding:16px;width:100%;font-size:16px;line-height:24px\">" +
            $"<tr><td style=\"color:#52606d\">Usuário</td><td style=\"font-weight:bold\">{H(usuario)}</td></tr>" +
            $"<tr><td style=\"color:#52606d\">Senha provisória</td><td style=\"font-weight:bold;font-family:monospace\">{H(senha)}</td></tr></table>" +
            "<p style=\"font-size:16px;line-height:24px\">No primeiro acesso, o portal pede para você criar uma senha nova. Pelo portal você vê e marca " +
            "consultas, baixa receitas, atestados e recibos e paga por PIX.</p>" +
            "<p style=\"font-size:14px;line-height:20px;color:#52606d\">Não reconhece este e-mail? Ignore-o e avise a recepção.</p>" +
            "<p style=\"font-size:14px;line-height:20px;color:#52606d\"><strong>Este é um e-mail automático. Não responda:</strong> as respostas não são lidas.</p>" +
            "</div></body></html>";
        return new MensagemDeEmail(para, assunto, html, texto, chave);
    }
}

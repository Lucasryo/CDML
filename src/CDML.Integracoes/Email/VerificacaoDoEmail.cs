using System.Globalization;
using System.Net.Mail;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Integracoes;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using Microsoft.Extensions.Options;

namespace CDML.Integracoes.Email;

/// <summary>
/// E-mail de teste e estado do e-mail para a tela Integrações. O teste sai pelo
/// <see cref="IEnvioDeEmail"/> configurado (SMTP; sem repetição automática) e grava uma linha na trilha do financeiro com o desfecho: é dela que o estado lê o
/// último teste, sem tabela nova.
/// <para>Chave de idempotência própria: "email-teste-" + usuário + endereço + minuto. Dois cliques
/// no mesmo minuto para o mesmo endereço não mandam dois e-mails (o modo Arquivo não grava de novo; o
/// SMTP recebe a mesma chave); um minuto depois, é um teste novo.</para>
/// </summary>
public sealed class VerificacaoDoEmail(
    IDadosDoFinanceiro dados,
    IUsuarioAtual usuario,
    IRelogio relogio,
    IEnvioDeEmail envio,
    IOptions<OpcoesDeEmail> opcoes,
    CDML.Aplicacao.Email.EnderecoPublicoDoSistema? enderecoPublico = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IVerificacaoDoEmail
{
    /// <summary>Prefixo da ação na trilha; o sufixo é o desfecho ("email.teste.sucesso"…).</summary>
    public const string AcaoNaTrilha = "email.teste";

    private const string EntidadeNaTrilha = "Email";

    private readonly OpcoesDeEmail _opcoes = opcoes.Value;

    public Task<Resultado<TesteDeEmail>> EnviarTesteAsync(string para, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasIntegracoes.Configurar, async () =>
        {
            var endereco = (para ?? string.Empty).Trim();
            if (!ConferenciaDeMensagem.EnderecoValido(endereco) || endereco.Contains(',', StringComparison.Ordinal) || endereco.Contains(';', StringComparison.Ordinal))
            {
                throw new RegraVioladaException("Digite um endereço de e-mail válido (um só), como nome@dominio.com.br.", "para");
            }

            var em = Agora;
            var resposta = await envio.EnviarAsync(Mensagem(endereco, em), ct).ConfigureAwait(false);
            var frase = Frase(resposta);
            var modo = Modo();

            Auditar($"{AcaoNaTrilha}.{Sufixo(resposta.Desfecho)}", EntidadeNaTrilha, null,
                Limitar($"E-mail de teste para {Mascarar(endereco)} (modo {modo}): {frase}", 500));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);

            return new TesteDeEmail(resposta.Desfecho, frase, em, resposta.IdentificadorNoProvedor);
        }, ct);

    public async Task<EstadoDoEnvioDeEmail> EstadoAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var prefixo = AcaoNaTrilha + ".";
        var ultimo = await Dados.PrimeiroAsync(
            Dados.Ler<RegistroDeAuditoria>()
                .Where(r => r.Entidade == EntidadeNaTrilha && r.Acao.StartsWith(prefixo))
                .OrderByDescending(r => r.Momento)
                .ThenByDescending(r => r.Id),
            ct).ConfigureAwait(false);

        var pendencias = Pendencias();
        return new EstadoDoEnvioDeEmail(
            Modo(),
            envio.Configurado,
            string.IsNullOrWhiteSpace(_opcoes.Remetente) ? null : _opcoes.Remetente.Trim(),
            ultimo is null ? null : Ler(ultimo),
            pendencias,
            Situacao(pendencias));
    }

    private ModoDoEnvioDeEmail Modo() => _opcoes.Modo switch
    {
        ModoDeEmail.Arquivo => ModoDoEnvioDeEmail.Arquivo,
        ModoDeEmail.Smtp => ModoDoEnvioDeEmail.Smtp,
        _ => ModoDoEnvioDeEmail.Desligado,
    };

    /// <summary>
    /// Desligado é desligado; Arquivo (com pasta) é "só em arquivo", porque nada chega a ninguém; SMTP só é "ligado"
    /// sem pendência e com o adaptador configurado. Qualquer falta no modo escolhido é "falta configurar".
    /// </summary>
    private SituacaoDoEnvioDeEmail Situacao(List<string> pendencias) => _opcoes.Modo switch
    {
        ModoDeEmail.Desligado => SituacaoDoEnvioDeEmail.Desligado,
        _ when pendencias.Count > 0 || !envio.Configurado => SituacaoDoEnvioDeEmail.FaltaConfigurar,
        ModoDeEmail.Arquivo => SituacaoDoEnvioDeEmail.SoEmArquivo,
        _ => SituacaoDoEnvioDeEmail.Ligado,
    };

    /// <summary>O que falta para o modo atual, com a frase que diz o que fazer. Nunca mostra a chave.</summary>
    private List<string> Pendencias()
    {
        var falta = new List<string>();
        switch (_opcoes.Modo)
        {
            case ModoDeEmail.Desligado:
                falta.Add("O envio de e-mail está desligado neste servidor. Peça a quem cuida do servidor para ligar o envio por SMTP.");
                break;
            case ModoDeEmail.Arquivo:
                if (string.IsNullOrWhiteSpace(_opcoes.Arquivo.Pasta))
                {
                    falta.Add("Falta a pasta onde o servidor grava os e-mails de teste (homologação). Peça a quem cuida do servidor.");
                }

                break;
            case ModoDeEmail.Smtp:
                if (string.IsNullOrWhiteSpace(_opcoes.Smtp.Servidor))
                {
                    falta.Add("Falta o servidor SMTP (na própria máquina, \"localhost\"). Peça a quem cuida do servidor.");
                }

                if (string.IsNullOrWhiteSpace(_opcoes.Smtp.Usuario) != string.IsNullOrWhiteSpace(_opcoes.Smtp.Senha))
                {
                    falta.Add("O SMTP tem usuário sem senha (ou senha sem usuário). Preencha os dois ou nenhum (o servidor da própria máquina não usa). Peça a quem cuida do servidor.");
                }

                if (string.IsNullOrWhiteSpace(_opcoes.Remetente))
                {
                    falta.Add("Falta o remetente dos e-mails, como \"Nome da Clínica <naoresponda@dominio-da-clinica>\". Peça a quem cuida do servidor.");
                }
                else if (!RemetenteValido(_opcoes.Remetente))
                {
                    falta.Add("O remetente configurado no servidor não é um endereço de e-mail válido. Use \"Nome da Clínica <naoresponda@dominio-da-clinica>\".");
                }

                break;
        }

        return falta;
    }

    /// <summary>A frase vai para a tela e para a trilha: por isso nunca leva o endereço inteiro.</summary>
    private string Frase(RespostaDeEmail r) => r.Desfecho switch
    {
        DesfechoExterno.Sucesso when _opcoes.Modo == ModoDeEmail.Arquivo =>
            "Gravado como arquivo na pasta de homologação. Nada foi enviado: abra o arquivo .eml para ver como o e-mail ficou.",
        DesfechoExterno.Sucesso =>
            "O provedor aceitou o e-mail de teste. Confira a caixa de entrada (e o spam) nos próximos minutos: aceito ainda não quer dizer entregue.",
        DesfechoExterno.Recusado =>
            "O provedor recusou o e-mail de teste. " + (r.Mensagem ?? "Confira o remetente e o servidor SMTP."),
        DesfechoExterno.NaoSeSabe =>
            "Não deu para confirmar o envio (" + SemPontoFinal(r.Mensagem ?? "sem resposta do provedor") + "). Ele pode ter saído: confira a caixa de entrada antes de testar de novo.",
        _ =>
            "O e-mail não está ligado neste servidor, então nada foi tentado. " + string.Join(' ', Pendencias()),
    };

    /// <summary>O corpo do e-mail de teste, na moldura única (MolduraDoEmail), como todo e-mail do sistema.</summary>
    internal static CDML.Aplicacao.Email.CorpoDoEmail CorpoDoTeste(string quem, string quando, string? enderecoPublico = null) =>
        CDML.Aplicacao.Email.MolduraDoEmail.Montar(
            new CDML.Aplicacao.Email.EmailNaMoldura("O e-mail está funcionando",
                [$"Este é o e-mail de teste pedido por {quem} em {quando} (horário de Brasília). Chegou: o envio está ligado."],
                Tipo: CDML.Aplicacao.Email.TipoDeEmail.Teste,
                PreCabecalho: "Teste do envio de e-mail do sistema da clínica."),
            new CDML.Aplicacao.Email.RodapeDoEmail(null, null, null, enderecoPublico));

    private MensagemDeEmail Mensagem(string para, DateTimeOffset em)
    {
        var quando = em.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
        var quem = Autor.Nome;
        var corpo = CorpoDoTeste(quem, quando, enderecoPublico?.Raiz);
        var html = corpo.Html;
        var texto = corpo.Texto;
        var minuto = em.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
        var chave = $"email-teste-{Usuario.Id?.ToString("N") ?? "sistema"}-{Resumo(para.ToLowerInvariant())}-{minuto}";
        return new MensagemDeEmail(para, "E-mail de teste do sistema da clínica", html, texto, chave);
    }

    private static UltimoTesteDeEmail Ler(RegistroDeAuditoria r)
    {
        var sufixo = r.Acao[(AcaoNaTrilha.Length + 1)..];
        var desfecho = sufixo switch
        {
            "sucesso" => DesfechoExterno.Sucesso,
            "recusado" => DesfechoExterno.Recusado,
            "naoconfigurado" => DesfechoExterno.NaoConfigurado,
            _ => DesfechoExterno.NaoSeSabe,
        };

        // Resumo: "E-mail de teste para f***@dominio (modo X): frase"
        var para = string.Empty;
        var frase = r.Resumo;
        const string inicio = "E-mail de teste para ";
        var doisPontos = r.Resumo.IndexOf("): ", StringComparison.Ordinal);
        if (r.Resumo.StartsWith(inicio, StringComparison.Ordinal) && doisPontos > 0)
        {
            var parenteses = r.Resumo.LastIndexOf(" (modo ", doisPontos, StringComparison.Ordinal);
            para = parenteses > inicio.Length ? r.Resumo[inicio.Length..parenteses] : string.Empty;
            frase = r.Resumo[(doisPontos + 3)..];
        }

        return new UltimoTesteDeEmail(r.Momento, r.UsuarioNome, para, desfecho, frase);
    }

    private static string Sufixo(DesfechoExterno d) => d switch
    {
        DesfechoExterno.Sucesso => "sucesso",
        DesfechoExterno.Recusado => "recusado",
        DesfechoExterno.NaoConfigurado => "naoconfigurado",
        _ => "naosesabe",
    };

    /// <summary>"fulano@exemplo.com.br" → "f***@exemplo.com.br": a trilha não guarda o endereço inteiro.</summary>
    public static string Mascarar(string endereco)
    {
        var arroba = endereco.IndexOf('@', StringComparison.Ordinal);
        return arroba <= 0 ? "***" : endereco[0] + "***" + endereco[arroba..];
    }

    private static bool RemetenteValido(string remetente)
    {
        try
        {
            return new MailAddress(remetente.Trim()).Host.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string Resumo(string texto) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(texto)))[..16].ToLowerInvariant();

    private static string SemPontoFinal(string texto) => texto.TrimEnd().TrimEnd('.');

    private static string Limitar(string texto, int limite) => texto.Length <= limite ? texto : texto[..(limite - 1)] + "…";
}

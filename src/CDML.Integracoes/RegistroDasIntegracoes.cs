using System.Net.Http.Headers;
using CDML.Aplicacao.Portas;
using CDML.Integracoes.Assistente;
using CDML.Integracoes.Calendario;
using CDML.Integracoes.Cnpj;
using CDML.Integracoes.Email;
using CDML.Integracoes.Extrato;
using CDML.Integracoes.Pix;
using CDML.Integracoes.Tiss;
using CDML.Integracoes.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Integracoes;

/// <summary>Registro dos adaptadores (extrato, PIX, CNPJ, calendário, e-mail). Dono: frente das integrações.</summary>
public static class RegistroDasIntegracoes
{
    public static IServiceCollection AddIntegracoes(this IServiceCollection servicos, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);

        // Calendário: feriados locais são cadastro do financeiro. Com o cadastro registrado (AddInfraestrutura
        // vem antes no Program.cs), o calendário lê dele; sem ele, nenhum feriado local.
        if (servicos.Any(d => d.ServiceType == typeof(CDML.Aplicacao.Financeiro.IFeriadosLocaisCadastrados)))
        {
            servicos.TryAddSingleton<IFeriadosLocais, FeriadosLocaisDoCadastro>();
        }
        else
        {
            servicos.TryAddSingleton<IFeriadosLocais, SemFeriadosLocais>();
        }
        servicos.AddScoped<ICalendarioDeDiasUteis, CalendarioBancario>();

        servicos.AddSingleton<IGeradorDePix, GeradorDePixEstatico>();

        // Extrato: o mesmo objeto lê o arquivo e sugere o mapeamento da planilha.
        servicos.AddSingleton<ImportadorDeExtrato>();
        servicos.AddSingleton<IImportadorDeExtrato>(sp => sp.GetRequiredService<ImportadorDeExtrato>());
        servicos.AddSingleton<ISugestaoDeMapeamento>(sp => sp.GetRequiredService<ImportadorDeExtrato>());

        // TISS (etapa 2, só arquivo): lote de guias e demonstrativo de retorno, com os XSD oficiais embutidos.
        servicos.AddSingleton<IGeradorDeLoteTiss, GeradorDeLoteTiss>();
        servicos.AddSingleton<ILeitorDeDemonstrativoTiss, LeitorDeDemonstrativoTiss>();

        RegistrarCnpj(servicos, configuracao);
        RegistrarEmail(servicos, configuracao);
        RegistrarWhatsApp(servicos, configuracao);
        // v115: a sala de vídeo da teleconsulta (sem Teleconsulta__Adaptador, nenhuma: não chama ninguém).
        CDML.Integracoes.Teleconsulta.RegistroDaTeleconsulta.AddTeleconsulta(servicos, configuracao);
        RegistrarAssistente(servicos, configuracao);

        // E-mail de teste e estado do e-mail: gravam na trilha do financeiro, então só existem com a
        // persistência do financeiro registrada (AddInfraestrutura vem antes no Program.cs).
        if (servicos.Any(d => d.ServiceType == typeof(CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro)))
        {
            servicos.AddScoped<IVerificacaoDoEmail, VerificacaoDoEmail>();
        }

        // Imagens DICOM em PDF (v84): fo-dicom (MS-PL) + codecs nativos (fo-dicom.Codecs, MS-PL/BSD); PNG e PDF próprios, sem
        // serviço externo.
        servicos.TryAddSingleton<CDML.Aplicacao.Consultorio.Dicom.IProcessadorDeExameDicom, CDML.Integracoes.Dicom.ProcessadorDeExameDicom>();
        servicos.TryAddSingleton<CDML.Aplicacao.Consultorio.Dicom.IGeradorDePdfDoExameDicom, CDML.Integracoes.Dicom.PdfDoExameDicom>();
        // A fila, o serviço e o segundo plano entram na composição da Web (DicomNaWeb.AddDicom), que tem o banco.

        return servicos;
    }

    // Os HttpClient nomeados não têm nenhum tratador de repetição: o IHttpClientFactory padrão não
    // repete nada. A única repetição é a do e-mail, feita no próprio adaptador e protegida pela
    // chave de idempotência. O tempo limite do HttpClient é uma rede de segurança; o que vale é o
    // tempo limite curto de cada adaptador, que vira NaoSeSabe.
    private static void RegistrarCnpj(IServiceCollection servicos, IConfiguration configuracao)
    {
        var secao = configuracao.GetSection(OpcoesDeCnpj.Secao);
        var opcoes = secao.Get<OpcoesDeCnpj>() ?? new OpcoesDeCnpj();
        servicos.Configure<OpcoesDeCnpj>(secao);
        servicos.AddMemoryCache();
        servicos.AddHttpClient(ConsultaDeCnpjBrasilApi.NomeDoCliente, cliente =>
        {
            cliente.BaseAddress = new Uri(opcoes.Endereco);
            cliente.Timeout = TimeSpan.FromSeconds(opcoes.TempoLimiteEmSegundos + 5);
            cliente.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CDML", "1.0"));
            cliente.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        });
        servicos.AddSingleton<IConsultaDeCnpj, ConsultaDeCnpjBrasilApi>();
    }

    private static void RegistrarEmail(IServiceCollection servicos, IConfiguration configuracao)
    {
        var secao = configuracao.GetSection(OpcoesDeEmail.Secao);
        OpcoesDeEmail opcoes;
        try
        {
            opcoes = secao.Get<OpcoesDeEmail>() ?? new OpcoesDeEmail();
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException(
                "Email:Modo (variável Email__Modo) só aceita Desligado, Arquivo ou Smtp.", ex);
        }

        servicos.Configure<OpcoesDeEmail>(secao);
        switch (opcoes.Modo)
        {
            case ModoDeEmail.Arquivo:
                servicos.AddSingleton<IEnvioDeEmail, EmailEmArquivo>();
                break;
            case ModoDeEmail.Smtp:
                servicos.AddSingleton<IEnvioDeEmail, EmailPorSmtp>();
                break;
            default:
                servicos.AddSingleton<IEnvioDeEmail, EmailDesligado>();
                break;
        }
    }

    /// <summary>WhatsApp oficial (Cloud API): desligado por padrão; arquivo na homologação; CloudApi de verdade. Sem repetição automática.</summary>
    private static void RegistrarWhatsApp(IServiceCollection servicos, IConfiguration configuracao)
    {
        var secao = configuracao.GetSection(OpcoesDoWhatsApp.Secao);
        OpcoesDoWhatsApp opcoes;
        try
        {
            opcoes = secao.Get<OpcoesDoWhatsApp>() ?? new OpcoesDoWhatsApp();
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("WhatsApp:Modo (variável WhatsApp__Modo) só aceita Desligado, Arquivo ou CloudApi.", ex);
        }

        servicos.Configure<OpcoesDoWhatsApp>(secao);
        servicos.AddHttpClient(WhatsAppPelaCloudApi.NomeDoCliente, cliente =>
        {
            cliente.BaseAddress = new Uri(opcoes.Endereco);
            cliente.Timeout = TimeSpan.FromSeconds(opcoes.TempoLimiteEmSegundos + 5);
            cliente.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CDML", "1.0"));
        });

        servicos.AddSingleton<IEnvioDeTemplateDoWhatsApp, TemplatesDoCrm>();
        switch (opcoes.Modo)
        {
            case ModoDoEnvioDeWhatsApp.Arquivo:
                servicos.AddSingleton<IEnvioDeWhatsApp, WhatsAppEmArquivo>();
                break;
            case ModoDoEnvioDeWhatsApp.CloudApi:
                servicos.AddSingleton<IEnvioDeWhatsApp, WhatsAppPelaCloudApi>();
                break;
            default:
                servicos.AddSingleton<IEnvioDeWhatsApp, WhatsAppDesligado>();
                break;
        }
    }

    /// <summary>
    /// v115, assistente da consulta (IA): desligado por padrão; Falso nos testes e na prévia; Anthropic só com a chave por variável de
    /// ambiente (Assistente__ChaveApi). Modo Anthropic sem chave vale desligado: a instalação parte, e as ações não aparecem.
    /// </summary>
    public const string FraseAssistenteSemHttps = "Assistente:Endereco (variável Assistente__Endereco) precisa começar com https://: o rascunho clínico não sai sem criptografia.";

    public const string FraseAssistenteFalsoEmProducao =
        "Assistente:Modo=Falso (variável Assistente__Modo) só vale em desenvolvimento, nos testes e na prévia: em produção, use Desligado ou Anthropic.";

    /// <summary>Na partida: o endereço é https; o modo Falso (proposta fictícia) não sobe numa instalação de verdade.</summary>
    internal static void ConferirAssistente(OpcoesDoAssistente opcoes, IConfiguration configuracao)
    {
        if (opcoes.Modo == ModoDoAssistente.Desligado) return;
        if (!Uri.TryCreate(opcoes.Endereco?.Trim(), UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || u.UserInfo.Length > 0)
        {
            throw new InvalidOperationException(FraseAssistenteSemHttps);
        }

        if (opcoes.Modo == ModoDoAssistente.Falso && !AmbienteDeEnsaio(configuracao)) throw new InvalidOperationException(FraseAssistenteFalsoEmProducao);
    }

    /// <summary>Desenvolvimento, Testes ou a prévia (Telas:Previa / Telas:PreviaNoBanco). O ambiente vem da configuração do host.</summary>
    private static bool AmbienteDeEnsaio(IConfiguration configuracao)
    {
        var ambiente = configuracao["environment"] ?? configuracao["ASPNETCORE_ENVIRONMENT"] ?? configuracao["DOTNET_ENVIRONMENT"]
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        return ambiente is { } a && (a.Equals("Development", StringComparison.OrdinalIgnoreCase) || a.Equals("Testes", StringComparison.OrdinalIgnoreCase))
            || configuracao.GetValue<bool>("Telas:Previa") || configuracao.GetValue<bool>("Telas:PreviaNoBanco");
    }

    private static void RegistrarAssistente(IServiceCollection servicos, IConfiguration configuracao)
    {
        var secao = configuracao.GetSection(OpcoesDoAssistente.Secao);
        OpcoesDoAssistente opcoes;
        try
        {
            opcoes = secao.Get<OpcoesDoAssistente>() ?? new OpcoesDoAssistente();
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException("Assistente:Modo (variável Assistente__Modo) só aceita Desligado, Falso ou Anthropic.", ex);
        }

        ConferirAssistente(opcoes, configuracao);
        servicos.Configure<OpcoesDoAssistente>(secao);
        servicos.AddHttpClient(AssistentePelaAnthropic.NomeDoCliente, cliente => cliente.Timeout = TimeSpan.FromSeconds(opcoes.TempoLimiteEmSegundos + 5));
        switch (opcoes.Modo)
        {
            case ModoDoAssistente.Falso:
                servicos.TryAddSingleton<IAssistenteClinico, AssistenteFalso>();
                break;
            case ModoDoAssistente.Anthropic when opcoes.ComChave:
                servicos.TryAddSingleton<IAssistenteClinico, AssistentePelaAnthropic>();
                break;
            default:
                servicos.TryAddSingleton<IAssistenteClinico, AssistenteDesligado>();
                break;
        }
    }
}

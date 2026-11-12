using System.Globalization;
using System.Text;
using CDML.Aplicacao.Portas;
using QRCoder;

namespace CDML.Integracoes.Pix;

/// <summary>
/// PIX estático (copia e cola) no padrão BR Code do Banco Central (EMV QRCPS-MPM). Não fala com
/// banco nenhum: o pagamento aparece depois no extrato, e o <see cref="CobrancaPix.Identificador"/>
/// (campo 62/05) é o que ajuda a conciliar.
/// <para>Regras de escrita: acentos removidos; só ASCII imprimível; nome cortado em 25, cidade em
/// 15, identificador só com letras e números e cortado em 25 ("***" quando vazio); a mensagem
/// (26/02) é cortada para o campo 26 caber em 99 caracteres e some se não couber nada. Valor nulo
/// deixa o valor em aberto; valor com mais de duas casas é recusado (dinheiro tem duas casas e
/// arredondar aqui seria cobrar um valor que ninguém escolheu).</para>
/// <para>Chave inválida, nome ou cidade vazios e valor não positivo lançam
/// <see cref="ArgumentException"/> com o motivo em português: é configuração errada da clínica, e
/// um código que não paga é pior do que nenhum.</para>
/// </summary>
public sealed class GeradorDePixEstatico : IGeradorDePix
{
    private const string Gui = "br.gov.bcb.pix";
    private const int LimiteDoNome = 25;
    private const int LimiteDaCidade = 15;
    private const int LimiteDoIdentificador = 25;
    private const int LimiteDoCampo = 99;

    public PixGerado Gerar(CobrancaPix cobranca)
    {
        var payload = MontarPayload(cobranca);
        return new PixGerado(payload, GerarSvg(payload));
    }

    public static string MontarPayload(CobrancaPix cobranca)
    {
        ArgumentNullException.ThrowIfNull(cobranca);

        var chave = ValidadorDeChavePix.Ler(cobranca.Chave)
            ?? throw new ArgumentException(ValidadorDeChavePix.Validar(cobranca.Chave), nameof(cobranca));

        var nome = Cortar(Limpar(cobranca.NomeDoRecebedor), LimiteDoNome);
        if (nome.Length == 0)
        {
            throw new ArgumentException("Informe o nome do recebedor do PIX (até 25 letras, sem acento).", nameof(cobranca));
        }

        var cidade = Cortar(Limpar(cobranca.Cidade), LimiteDaCidade);
        if (cidade.Length == 0)
        {
            throw new ArgumentException("Informe a cidade do recebedor do PIX (até 15 letras, sem acento).", nameof(cobranca));
        }

        var contaPix = new StringBuilder()
            .Append(Campo("00", Gui))
            .Append(Campo("01", chave.Valor));
        var mensagem = Limpar(cobranca.Mensagem);
        var espaco = LimiteDoCampo - contaPix.Length - 4;
        if (mensagem.Length > 0 && espaco > 0)
        {
            contaPix.Append(Campo("02", Cortar(mensagem, espaco)));
        }

        var identificador = Cortar(new string(Limpar(cobranca.Identificador).Where(char.IsAsciiLetterOrDigit).ToArray()), LimiteDoIdentificador);
        if (identificador.Length == 0)
        {
            identificador = "***";
        }

        var payload = new StringBuilder()
            .Append(Campo("00", "01"))
            .Append(Campo("26", contaPix.ToString()))
            .Append(Campo("52", "0000"))
            .Append(Campo("53", "986"));

        if (cobranca.Valor is { } valor)
        {
            payload.Append(Campo("54", FormatarValor(valor)));
        }

        payload
            .Append(Campo("58", "BR"))
            .Append(Campo("59", nome))
            .Append(Campo("60", cidade))
            .Append(Campo("62", Campo("05", identificador)))
            .Append("6304");

        return payload.Append(Crc16.Calcular(payload.ToString())).ToString();
    }

    /// <summary>QR Code em SVG escalável (viewBox), correção de erro M, borda de 4 módulos.</summary>
    public static string GerarSvg(string payload)
    {
        using var gerador = new QRCodeGenerator();
        using var dados = gerador.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(dados).GetGraphic(8, "#000000", "#ffffff", true, SvgQRCode.SizingMode.ViewBoxAttribute);
    }

    /// <summary>Tira acentos e tudo o que não é ASCII imprimível; junta espaços.</summary>
    public static string Limpar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var semAcento = new StringBuilder();
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            semAcento.Append(c is >= ' ' and <= '~' ? c : ' ');
        }

        return string.Join(' ', semAcento.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string FormatarValor(decimal valor)
    {
        if (valor <= 0)
        {
            throw new ArgumentException("O valor do PIX precisa ser maior que zero; deixe em branco para quem paga digitar.", nameof(valor));
        }

        if (decimal.Round(valor, 2) != valor)
        {
            throw new ArgumentException("O valor do PIX tem no máximo duas casas decimais.", nameof(valor));
        }

        var texto = valor.ToString("0.00", CultureInfo.InvariantCulture);
        return texto.Length <= 13
            ? texto
            : throw new ArgumentException("Valor grande demais para um PIX copia e cola.", nameof(valor));
    }

    private static string Cortar(string texto, int limite) =>
        texto.Length <= limite ? texto : texto[..limite].TrimEnd();

    private static string Campo(string id, string valor) =>
        id + valor.Length.ToString("00", CultureInfo.InvariantCulture) + valor;
}

/// <summary>CRC16-CCITT-FALSE (polinômio 0x1021, valor inicial 0xFFFF), como o BR Code exige no campo 63.</summary>
public static class Crc16
{
    public static string Calcular(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(texto))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }

        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }
}

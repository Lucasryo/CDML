using System.IO.Compression;
using System.Text;
using CDML.Dominio.Cadastros;

namespace CDML.Testes.Financeiro.Notas;

/// <summary>XML fictícios de NF-e e NFS-e (nacional e ABRASF) para os testes. Nenhum dado real: CNPJ e CPF gerados.</summary>
internal static class NotasDeExemplo
{
    public static readonly string Clinica = DocumentoFiscal.CompletarCnpj("112223330001");
    public static readonly string Fornecedor = DocumentoFiscal.CompletarCnpj("445556660001");
    public static readonly string Laboratorio = DocumentoFiscal.CompletarCnpj("778889990001");
    public static readonly string Outra = DocumentoFiscal.CompletarCnpj("998887770001");

    public static string ChaveNFe(string emitente, int numero) =>
        string.Concat("35", "2611", emitente, "55", "001", numero.ToString("D9", System.Globalization.CultureInfo.InvariantCulture), "1", "00000001", "0");

    /// <summary>A chave da NF-e com o dígito verificador certo (módulo 11), como a do DANFE de verdade (rodada v86).</summary>
    public static string ChaveNFeValida(string emitente, int numero) =>
        ComDigito(string.Concat("35", "2611", emitente, "55", "001", numero.ToString("D9", System.Globalization.CultureInfo.InvariantCulture), "1", "00000001"));

    public static string ComDigito(string chave43)
    {
        int soma = 0, peso = 2;
        for (var i = chave43.Length - 1; i >= 0; i--)
        {
            soma += (chave43[i] - '0') * peso;
            peso = peso == 9 ? 2 : peso + 1;
        }

        var resto = soma % 11;
        return chave43 + (resto < 2 ? 0 : 11 - resto).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A chave da NFS-e nacional (50): município, ambiente, tipo de inscrição (2 = CNPJ), CNPJ, número, AAMM, código, DV.</summary>
    public static string ChaveNFSe(string prestador, int numero) =>
        string.Concat("3304557", "1", "2", prestador, numero.ToString("D13", System.Globalization.CultureInfo.InvariantCulture), "2611", "123456789", "7");

    public static string NFe(string emitente, string destinatario, int numero, decimal total, (string Venc, decimal Valor)[]? duplicatas = null, string cStat = "100",
        string emissao = "2026-11-10T10:00:00-03:00", string nomeDoEmitente = "Distribuidora Exemplo de Materiais Ltda", string? chave = null)
    {
        chave ??= ChaveNFe(emitente, numero);
        var dups = duplicatas is null ? string.Empty
            : "<cobr>" + string.Concat(duplicatas.Select((d, i) => $"<dup><nDup>{i + 1:000}</nDup><dVenc>{d.Venc}</dVenc><vDup>{V(d.Valor)}</vDup></dup>")) + "</cobr>";
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00"><NFe><infNFe Id="NFe{chave}" versao="4.00">
            <ide><mod>55</mod><serie>1</serie><nNF>{numero}</nNF><dhEmi>{emissao}</dhEmi></ide>
            <emit><CNPJ>{emitente}</CNPJ><xNome>{nomeDoEmitente}</xNome><enderEmit><xLgr>Rua Fictícia</xLgr><nro>10</nro></enderEmit></emit>
            <dest><CNPJ>{destinatario}</CNPJ><xNome>Clínica Exemplo</xNome></dest>
            <total><ICMSTot><vNF>{V(total)}</vNF></ICMSTot></total>{dups}
            </infNFe></NFe><protNFe><infProt><chNFe>{chave}</chNFe><cStat>{cStat}</cStat></infProt></protNFe></nfeProc>
            """;
    }

    public static string NFSeNacional(string prestador, string tomadorCpf, string tomadorNome, int numero, decimal valor, string emissao = "2026-11-12T09:00:00-03:00")
    {
        var chave = string.Concat("3304557", "2", prestador, numero.ToString("D13", System.Globalization.CultureInfo.InvariantCulture), "2611", "123456789").PadRight(50, '1')[..50];
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <NFSe xmlns="http://www.sped.fazenda.gov.br/nfse" versao="1.00"><infNFSe Id="NFS{chave}">
            <nNFSe>{numero}</nNFSe><dhProc>{emissao}</dhProc>
            <emit><CNPJ>{prestador}</CNPJ><xNome>Clínica Exemplo</xNome></emit>
            <valores><vLiq>{V(valor)}</vLiq></valores>
            <DPS><infDPS><dhEmi>{emissao}</dhEmi><prest><CNPJ>{prestador}</CNPJ></prest><toma><CPF>{tomadorCpf}</CPF><xNome>{tomadorNome}</xNome></toma>
            <valores><vServPrest><vServ>{V(valor)}</vServ></vServPrest></valores></infDPS></DPS>
            </infNFSe></NFSe>
            """;
    }

    public static string NFSeAbrasf(string prestador, string tomador, int numero, decimal valor, bool cancelada = false) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <CompNfse xmlns="http://www.abrasf.org.br/nfse.xsd"><Nfse><InfNfse><Numero>{numero}</Numero><CodigoVerificacao>ABC123</CodigoVerificacao>
        <DataEmissao>2026-11-11T10:00:00</DataEmissao><Servico><Valores><ValorServicos>{V(valor)}</ValorServicos></Valores></Servico>
        <PrestadorServico><IdentificacaoPrestador><CpfCnpj><Cnpj>{prestador}</Cnpj></CpfCnpj></IdentificacaoPrestador><RazaoSocial>Laboratório Exemplo de Análises</RazaoSocial></PrestadorServico>
        <TomadorServico><IdentificacaoTomador><CpfCnpj><Cnpj>{tomador}</Cnpj></CpfCnpj></IdentificacaoTomador><RazaoSocial>Clínica Exemplo</RazaoSocial></TomadorServico>
        </InfNfse></Nfse>{(cancelada ? "<NfseCancelamento><Confirmacao><DataHora>2026-11-12T10:00:00</DataHora></Confirmacao></NfseCancelamento>" : string.Empty)}</CompNfse>
        """;

    public static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    /// <summary>Um "PDF" fictício (só o cabeçalho e um texto): o sistema não lê o PDF, só guarda.</summary>
    public static byte[] Pdf(string texto) => Encoding.ASCII.GetBytes($"%PDF-1.4\n% DANFE fictício: {texto}\n%%EOF\n");

    public static byte[] Zip(params (string Nome, byte[] Conteudo)[] arquivos)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (nome, conteudo) in arquivos)
            {
                using var s = zip.CreateEntry(nome, CompressionLevel.Optimal).Open();
                s.Write(conteudo);
            }
        }

        return m.ToArray();
    }

    private static string V(decimal v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}

namespace CDML.Web.Telas.Financeiro;

/// <summary>
/// O que a pessoa digitou na DMED vive enquanto a sessão do navegador vive: ir à ficha do paciente completar o CPF e voltar
/// não apaga o declarante. Fica só na memória do circuito; nada vai para o banco nem para o navegador.
/// </summary>
public sealed class MemoriaDaDmed
{
    public int? Ano { get; set; }

    public Formulario Declarante { get; } = new();

    public sealed class Formulario
    {
        public string? Cnpj { get; set; }
        public string? Nome { get; set; }
        public string? CpfResponsavel { get; set; }
        public string? Cnes { get; set; }
        public string? CpfPreenchedor { get; set; }
        public string? NomePreenchedor { get; set; }
        public string? Ddd { get; set; }
        public string? Telefone { get; set; }
        public string? Email { get; set; }
    }
}

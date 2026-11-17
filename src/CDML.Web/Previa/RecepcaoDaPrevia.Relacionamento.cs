using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.Relacionamento;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CDML.Dominio.Financeiro;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// Recepção v8 · relacionamento na prévia: o motor de verdade (ConsultasDoRelacionamento) sobre os mesmos dados fictícios, e
/// pacientes fictícios que fazem aniversário hoje e nesta semana (datas relativas a hoje, para a prévia nunca ficar vazia).
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IRelacionamentoNaTela Relacionamento(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new RelacionamentoSobreOMotor(new ConsultasDoRelacionamento(dados, usuario, relogio, _calendario));
    }

    /// <summary>Dois aniversariantes hoje (um sem celular, para o botão faltar com motivo) e três nos próximos dias.</summary>
    private static void SemearAniversarios(DadosEmMemoria d, DateOnly hoje, DateTimeOffset agora)
    {
        var autor = new Autor(null, "Joana Matos");
        var n = 90;
        void Aniversariante(string nome, int anos, int daquiADias, bool comCelular = true)
        {
            n++;
            var dia = hoje.AddDays(daquiADias);
            var nascimento = new DateOnly(dia.Year - anos, dia.Month, dia.Month == 2 && dia.Day == 29 ? 28 : dia.Day);
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, nome, Cpf($"8{n:D2}271{n:D2}6"[..9]), agora);
            if (comCelular)
            {
                c.DefinirContato(null, $"(00) 9{n:D4}-{2000 + n:D4}", null);
            }

            d.Por(c);
            d.Por(Paciente.Criar(c, new FichaInformada(null, nascimento, SexoDoPaciente.NaoInformado, null, null, null, null, null, null), hoje, autor, agora));
        }

        Aniversariante("Glória Antunes Prado", 64, 0);
        Aniversariante("Murilo Teixeira Campos", 31, 0, comCelular: false);
        Aniversariante("Sônia Ribas Falcão", 47, 2);
        Aniversariante("Valter Quintela Souto", 72, 4);
        Aniversariante("Yara Mendonça Leite", 29, 6);
    }
}

using System.IO.Compression;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.IO.Buffer;

namespace CDML.Testes.Consultorio.Dicom;

/// <summary>
/// DICOM inventado para os testes (v84): nenhum arquivo de paciente real. Cada imagem é um degradê gerado aqui, com os campos que a
/// leitura usa (estudo, série, número, modalidade, paciente fictício, janela/nível quando pedido).
/// </summary>
internal static class DicomFicticio
{
    public const string Estudo = "1.2.826.0.1.3680043.8.498.1";

    public static byte[] Cinza16(string serie, int numero, string modalidade = "CT", bool comJanela = true, string paciente = "FICTICIA^PACIENTE",
        string? nascimento = "19900310", int lado = 64, int quadros = 1, bool monocromo1 = false, string? estudo = null, string? acesso = null)
    {
        var ds = Base(serie, numero, modalidade, paciente, nascimento, estudo, acesso);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, monocromo1 ? "MONOCHROME1" : "MONOCHROME2");
        ds.AddOrUpdate(DicomTag.Rows, (ushort)lado);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)lado);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)16);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)12);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)11);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
        ds.AddOrUpdate(DicomTag.RescaleSlope, "1");
        ds.AddOrUpdate(DicomTag.RescaleIntercept, "-1024");
        if (comJanela)
        {
            ds.AddOrUpdate(DicomTag.WindowCenter, "40");
            ds.AddOrUpdate(DicomTag.WindowWidth, "400");
        }

        if (quadros > 1)
        {
            ds.AddOrUpdate(DicomTag.NumberOfFrames, quadros.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var pixels = DicomPixelData.Create(ds, true);
        for (var q = 0; q < quadros; q++)
        {
            var b = new byte[lado * lado * 2];
            for (var i = 0; i < lado * lado; i++)
            {
                var v = (ushort)((i % lado * 4000 / lado) + (q * 10));
                b[2 * i] = (byte)(v & 0xFF);
                b[(2 * i) + 1] = (byte)(v >> 8);
            }

            pixels.AddFrame(new MemoryByteBuffer(b));
        }

        return Salvar(ds);
    }

    public static byte[] Rgb(string serie, int numero, int lado = 48)
    {
        var ds = Base(serie, numero, "US", "FICTICIA^PACIENTE", "19900310");
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "RGB");
        ds.AddOrUpdate(DicomTag.Rows, (ushort)lado);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)lado);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)8);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)8);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)7);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)3);
        ds.AddOrUpdate(DicomTag.PlanarConfiguration, (ushort)0);
        var pixels = DicomPixelData.Create(ds, true);
        var b = new byte[lado * lado * 3];
        for (var i = 0; i < lado * lado; i++)
        {
            b[3 * i] = 200;
            b[(3 * i) + 1] = (byte)(i % lado * 4);
            b[(3 * i) + 2] = 30;
        }

        pixels.AddFrame(new MemoryByteBuffer(b));
        return Salvar(ds);
    }

    /// <summary>O mesmo cinza, comprimido em JPEG sem perda (prova os codecs nativos do fo-dicom.Codecs).</summary>
    public static byte[] CinzaJpeg(string serie, int numero)
    {
        var original = DicomFile.Open(new MemoryStream(Cinza16(serie, numero, "MR")));
        var jpeg = new DicomTranscoder(original.Dataset.InternalTransferSyntax, DicomTransferSyntax.JPEGProcess14SV1).Transcode(original);
        using var s = new MemoryStream();
        jpeg.Save(s);
        return s.ToArray();
    }

    /// <summary>Um DICOMDIR (sem pixels): a leitura não o conta como imagem.</summary>
    public static byte[] SemImagem()
    {
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.SOPClassUID, DicomUID.MediaStorageDirectoryStorage },
            { DicomTag.SOPInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID() },
        };
        return Salvar(ds);
    }

    public static byte[] Zip(params (string Nome, byte[] Conteudo)[] arquivos)
    {
        using var s = new MemoryStream();
        using (var z = new ZipArchive(s, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (nome, conteudo) in arquivos)
            {
                using var e = z.CreateEntry(nome, CompressionLevel.Optimal).Open();
                e.Write(conteudo);
            }
        }

        return s.ToArray();
    }

    private static DicomDataset Base(string serie, int numero, string modalidade, string paciente, string? nascimento, string? estudo = null, string? acesso = null)
    {
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.SpecificCharacterSet, "ISO_IR 192" }, // UTF-8, como as máquinas declaram
            { DicomTag.SOPClassUID, DicomUID.SecondaryCaptureImageStorage },
            { DicomTag.SOPInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID() },
            { DicomTag.StudyInstanceUID, estudo ?? Estudo },
            { DicomTag.SeriesInstanceUID, $"{estudo ?? Estudo}.{serie}" },
            { DicomTag.SeriesNumber, serie },
            { DicomTag.InstanceNumber, numero.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            { DicomTag.Modality, modalidade },
            { DicomTag.StudyDescription, "Exame fictício de teste" },
            { DicomTag.SeriesDescription, $"Série fictícia {serie}" },
            { DicomTag.StudyDate, "20261110" },
            { DicomTag.PatientName, paciente },
        };
        if (nascimento is not null)
        {
            ds.Add(DicomTag.PatientBirthDate, nascimento);
        }

        if (acesso is not null)
        {
            ds.Add(DicomTag.AccessionNumber, acesso);
        }

        return ds;
    }

    private static byte[] Salvar(DicomDataset ds)
    {
        using var s = new MemoryStream();
        new DicomFile(ds).Save(s);
        return s.ToArray();
    }
}

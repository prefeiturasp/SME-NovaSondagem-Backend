using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SME.Sondagem.Dominio.Entidades;
using SME.Sondagem.Dominio.Entidades.Sondagem;
using System.Diagnostics.CodeAnalysis;

namespace SME.Sondagem.Dados.Mapeamentos;

[ExcludeFromCodeCoverage]
public class RespostaAlunoMap : IEntityTypeConfiguration<RespostaAluno>
{
    private const string FiltroNaoExcluido = "excluido = false";

    public void Configure(EntityTypeBuilder<RespostaAluno> builder)
    {
        builder.ToTable("resposta_aluno");

        builder.HasKey(x => x.Id).HasName("pk_resposta_aluno");
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();

        builder.Property(x => x.SondagemId)
            .HasColumnName("sondagem_id")
            .IsRequired();

        builder.Property(x => x.AlunoId)
            .HasColumnName("aluno_id")
            .IsRequired();

        builder.Property(x => x.QuestaoId)
            .HasColumnName("questao_id")
            .IsRequired();

        builder.Property(x => x.OpcaoRespostaId)
            .HasColumnName("opcao_resposta_id")
            .IsRequired(false);

        builder.Property(x => x.DataResposta)
            .HasColumnName("data_resposta")
            .HasDefaultValueSql("CURRENT_TIMESTAMP");

        builder.Property(x => x.Excluido)
            .HasColumnName("excluido")
            .HasDefaultValue(false);

        builder.Property(x => x.BimestreId)
            .HasColumnName("bimestre_id").HasMaxLength(10)
            .IsRequired(false);

        builder.Property(x => x.TurmaId)
               .HasColumnName("turma_id").HasMaxLength(20)
               .IsRequired(false);
        
        builder.Property(x => x.UeId)
               .HasColumnName("ue_id").HasMaxLength(20)
               .IsRequired(false);
        
        builder.Property(x => x.DreId)
               .HasColumnName("dre_id").HasMaxLength(20)
               .IsRequired(false);
        
        builder.Property(x => x.ModalidadeId)
               .HasColumnName("modalidade_id")
               .IsRequired(false);

        builder.Property(x => x.AnoTurma)
               .HasColumnName("ano_turma")
               .IsRequired(false);

        builder.Property(x => x.AnoLetivo)
            .HasColumnName("ano_letivo")
            .IsRequired(false);


        builder.Property(x => x.RacaCorId)
                .HasColumnName("raca_cor_id").IsRequired(false);

        builder.Property(x => x.GeneroSexoId)
            .HasColumnName("genero_sexo_id").IsRequired(false);

        builder.Property(x => x.Aee).HasColumnName("aee").HasDefaultValue(false);
        builder.Property(x => x.Pap).HasColumnName("pap").HasDefaultValue(false);
        builder.Property(x => x.Deficiente).HasColumnName("deficiente").HasDefaultValue(false);

        builder.Property(x => x.SemestreId)
            .HasColumnName("semestre_id")
            .IsRequired(false);


        ConfigurarAuditoria(builder);


        builder.HasIndex(x => new { x.SondagemId, x.TurmaId, x.AlunoId, x.QuestaoId, x.BimestreId })
                        .HasDatabaseName("uk_resposta_sondagem_aluno_questao")
                        .IsUnique()
                        .HasFilter(FiltroNaoExcluido);

        builder.HasIndex(x => new { x.AnoLetivo, x.ModalidadeId, x.DreId, x.UeId, x.BimestreId })
                        .HasDatabaseName("ix_resposta_aluno_consolidado")
                        .HasFilter(FiltroNaoExcluido)
                        .IsCreatedConcurrently();

        builder.HasIndex(x => new { x.TurmaId, x.AnoLetivo })
                        .HasDatabaseName("ix_resposta_aluno_turma_ano")
                        .HasFilter(FiltroNaoExcluido)
                        .IsCreatedConcurrently();

        builder.HasIndex(x => new { x.QuestaoId, x.AnoLetivo, x.ModalidadeId, x.AnoTurma })
                        .HasDatabaseName("ix_resposta_aluno_questao_filtros")
                        .HasFilter(FiltroNaoExcluido)
                        .IsCreatedConcurrently();

        builder.HasOne(x => x.Sondagem)
            .WithMany(x => x.Respostas)
            .HasForeignKey(x => x.SondagemId)
            .HasConstraintName("fk_resposta_sondagem")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Questao)
            .WithMany(x => x.Respostas)
            .HasForeignKey(x => x.QuestaoId)
            .HasConstraintName("fk_resposta_questao");

        builder.HasOne(x => x.OpcaoResposta)
            .WithMany(x => x.Respostas)
            .HasForeignKey(x => x.OpcaoRespostaId)
            .HasConstraintName("fk_resposta_opcao")
            .IsRequired(false);

        builder.HasOne(x => x.Bimestre)
            .WithMany(x => x.RespostaAlunos)
            .HasForeignKey(x => x.BimestreId)
            .HasConstraintName("fk_bimestre_resposta_aluno");

        builder.HasOne(x => x.RacaCor)
                        .WithMany(x => x.RespostaAlunos)
                        .HasForeignKey(x => x.RacaCorId)
                        .HasConstraintName("fk_raca_cor_resposta_aluno");

        builder.HasOne(x => x.GeneroSexo)
                .WithMany(x => x.RespostaAlunos)
                .HasForeignKey(x => x.GeneroSexoId)
                .HasConstraintName("fk_genero_sexo_resposta_aluno");

        builder.HasOne(x => x.Semestre)
            .WithMany(x => x.RespostaAlunos)
            .HasForeignKey(x => x.SemestreId)
            .HasConstraintName("fk_semestre_resposta_aluno")
            .IsRequired(false);

    }

    private static void ConfigurarAuditoria(EntityTypeBuilder<RespostaAluno> builder)
    {
        builder.Property(x => x.CriadoEm).HasColumnName("criado_em").IsRequired();
        builder.Property(x => x.CriadoPor).HasColumnName("criado_por").HasMaxLength(200).IsRequired();
        builder.Property(x => x.AlteradoEm).HasColumnName("alterado_em");
        builder.Property(x => x.AlteradoPor).HasColumnName("alterado_por").HasMaxLength(200);
        builder.Property(x => x.CriadoRF).HasColumnName("criado_rf").HasMaxLength(200).IsRequired();
        builder.Property(x => x.AlteradoRF).HasColumnName("alterado_rf").HasMaxLength(200);
    }
}

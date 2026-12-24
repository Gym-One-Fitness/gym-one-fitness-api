using GymOneFitness.Users.Contracts;
using GymOneFitness.Users.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GymOneFitness.Users.Infrastructure.Persistence;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", "users", table =>
        {
            table.HasCheckConstraint(
                "ck_users_status",
                $"status IN ('{UserStatus.Active}', '{UserStatus.Suspended}')");
            table.HasCheckConstraint("ck_users_issuer_not_blank", "char_length(btrim(issuer)) > 0");
            table.HasCheckConstraint("ck_users_subject_not_blank", "char_length(btrim(subject)) > 0");
            table.HasCheckConstraint("ck_users_version_positive", "version >= 1");
        });
        builder.HasKey(user => user.Id).HasName("pk_users");
        builder.Property(user => user.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(user => user.Issuer).HasColumnName("issuer").IsRequired();
        builder.Property(user => user.Subject).HasColumnName("subject").IsRequired();
        builder.Property(user => user.Status).HasColumnName("status").IsRequired();
        builder.Property(user => user.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(user => user.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Property(user => user.Version)
            .HasColumnName("version")
            .HasDefaultValue(1L)
            .IsConcurrencyToken()
            .IsRequired();
        builder.HasIndex(user => new { user.Issuer, user.Subject })
            .IsUnique()
            .HasDatabaseName("uq_users_issuer_subject");
    }
}

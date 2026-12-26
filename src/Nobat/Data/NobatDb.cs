using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Nobat.Data;

public class NobatDb(DbContextOptions<NobatDb> options) : DbContext(options)
{
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<WorkingHour> WorkingHours => Set<WorkingHour>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<BookedSlot> BookedSlots => Set<BookedSlot>();
    public DbSet<PhoneCode> PhoneCodes => Set<PhoneCode>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Business>(b =>
        {
            b.HasIndex(x => x.Slug).IsUnique();
            b.Property(x => x.Slug).HasMaxLength(40);
            b.Property(x => x.Name).HasMaxLength(80);
        });
        model.Entity<Staff>(s =>
        {
            s.HasIndex(x => x.Username).IsUnique();
            s.Property(x => x.Username).HasMaxLength(40);
            s.Property(x => x.Name).HasMaxLength(60);
            s.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Service>(s =>
        {
            s.Property(x => x.Name).HasMaxLength(60);
            s.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<WorkingHour>(w =>
        {
            w.HasKey(x => new { x.StaffId, x.Day, x.Start });
            w.HasOne<Staff>().WithMany().HasForeignKey(x => x.StaffId);
        });
        model.Entity<Appointment>(a =>
        {
            a.Property(x => x.CustomerName).HasMaxLength(60);
            a.Property(x => x.Phone).HasMaxLength(11);
            a.Property(x => x.CancelKey).HasMaxLength(32);
            a.HasIndex(x => x.CancelKey).IsUnique();
            a.HasIndex(x => new { x.BusinessId, x.StartUtc });
            a.HasIndex(x => x.RemindAtUtc);
            a.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<Staff>().WithMany().HasForeignKey(x => x.StaffId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<Service>().WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<BookedSlot>(s =>
        {
            s.HasKey(x => new { x.StaffId, x.StartUtc });
            s.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId);
        });
        model.Entity<PhoneCode>(p =>
        {
            p.HasKey(x => x.Phone);
            p.Property(x => x.Phone).HasMaxLength(11);
            p.Property(x => x.CodeHash).HasMaxLength(64);
        });
    }

    // SQL Server forgets that a time is UTC. Without this mark, browsers would show it hours off.
    protected override void ConfigureConventions(ModelConfigurationBuilder conventions) =>
        conventions.Properties<DateTime>().HaveConversion<UtcConverter>();

    private class UtcConverter() : ValueConverter<DateTime, DateTime>(time => time, time => DateTime.SpecifyKind(time, DateTimeKind.Utc));
}

public static class DbErrors
{
    // 2601 = a unique index refused the row, 2627 = the primary key did.
    public static bool IsDuplicate(this DbUpdateException e) => e.InnerException is SqlException { Number: 2601 or 2627 };
}

using D_Mendez_Empanadas.Data.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;

namespace D_Mendez_Empanadas.Data.Context
{
    public class DMendezEmpanadasContext: DbContext
    {
        public DMendezEmpanadasContext(DbContextOptions<DMendezEmpanadasContext> options)
            :base(options)
        {
        }

        public virtual DbSet<TestEntity> TestEntity => Set<TestEntity>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TestEntity>(entity =>
            {
                entity.HasKey("IdTest");

                entity.Property("nameTest")
                .HasMaxLength(50);
            });
        }
    }
}

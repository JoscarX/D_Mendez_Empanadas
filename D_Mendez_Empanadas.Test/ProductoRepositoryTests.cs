using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.EntityFrameworkCore;
using D_Mendez_Empanadas.Data.Context;
using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Data.Repositories;

namespace D_Mendez_Empanadas.Test
{
    public class ProductoRepositoryTests
    {
        [Fact]
        public async Task AgregarTestEntity_DebeGuardarTestEntity()
        {
            // Arrange
            var options = new DbContextOptionsBuilder<DMendezEmpanadasContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            await using var context = new DMendezEmpanadasContext(options);

            var repository = new TestEntityRepository(context);

            var entity = new TestEntity
            {
                IdTest = Guid.NewGuid().ToString(),
                nameTest = "Test1"
            };

            // Act
            await repository.SetTestEntity(entity);

            // Assert
            var resultado = await repository.GetTestEntityById(entity.IdTest);

            Assert.NotNull(resultado);
            Assert.Equal("Test1", resultado.nameTest);
        }
    }
}

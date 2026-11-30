using D_Mendez_Empanadas.Data.Context;
using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Data.Interfaces;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;

namespace D_Mendez_Empanadas.Data.Repositories
{
    public class TestEntityRepository : ITestEntity
    {
        private readonly DMendezEmpanadasContext _context;

        public TestEntityRepository(DMendezEmpanadasContext context)
        {
            this._context = context;
        }

        public async Task<IEnumerable<TestEntity>> GetAllTestEntity()
        {
            var entities = await _context.TestEntity.ToListAsync();
            return entities;
        }

        public async Task<TestEntity?> GetTestEntityById(string id)
        {
            var entityFound = await _context.TestEntity.Where(e => e.IdTest == id).FirstOrDefaultAsync();

            if (entityFound != null)
                return entityFound;

            return null;
        }

        public async Task<TestEntity> SetTestEntity(TestEntity obj)
        {
            var newTestEntity = new TestEntity
            {
                IdTest = obj.IdTest,
                nameTest = obj.nameTest
            };

            await _context.TestEntity.AddAsync(newTestEntity);
            await _context.SaveChangesAsync();

            return newTestEntity;
        }
    }
}

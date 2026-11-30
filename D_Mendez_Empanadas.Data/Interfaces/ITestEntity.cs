using D_Mendez_Empanadas.Data.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace D_Mendez_Empanadas.Data.Interfaces
{
    public interface ITestEntity
    {
        Task<IEnumerable<TestEntity>> GetAllTestEntity();
        Task<TestEntity?> GetTestEntityById(string id);
        Task<TestEntity> SetTestEntity(TestEntity obj);
    }
}

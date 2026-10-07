using D_Mendez_Empanadas.Data.Entities;
using D_Mendez_Empanadas.Data.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace D_Mendez_Empanadas.Web.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class TestEntityController : ControllerBase
    {
        private readonly ITestEntity _repository;

        public TestEntityController(ITestEntity repository)
        {
            this._repository = repository;
        }

        [HttpGet("GetAllTestEntity")]
        public async Task<IActionResult> GetAllTestEntity()
        {
            try
            {
                var entities = await _repository.GetAllTestEntity();
                return Ok(entities);
            }
            catch (Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpGet("GetTestEntityById")]
        public async Task<IActionResult> GetTestEntityById(string id)
        {
            try
            {
                var entity = await _repository.GetTestEntityById(id);
                return Ok(entity);
            }
            catch (Exception ex) 
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpPost("SetTestEntity")]
        public async Task<IActionResult> SetTestEntity(TestEntity obj)
        {
            try
            {
                var result = await _repository.SetTestEntity(obj);
                return Ok(result);
            }
            catch(Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }

    }
}

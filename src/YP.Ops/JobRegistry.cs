using System.Collections.Generic;
using System.Linq;
using YP.Ops.Core.Models;

namespace YP.Ops
{
    /// <summary>已注册作业的集合。</summary>
    public interface IOpsJobRegistry
    {
        IReadOnlyList<OpsJobDefinition> Jobs { get; }
        OpsJobDefinition Find(string name);
    }

    public class OpsJobRegistry : IOpsJobRegistry
    {
        private readonly IReadOnlyList<OpsJobDefinition> _jobs;

        public OpsJobRegistry(IEnumerable<OpsJobDefinition> jobs)
        {
            _jobs = jobs.ToList().AsReadOnly();
        }

        public IReadOnlyList<OpsJobDefinition> Jobs => _jobs;

        public OpsJobDefinition Find(string name)
        {
            return _jobs.FirstOrDefault(j => string.Equals(j.Name, name, System.StringComparison.OrdinalIgnoreCase));
        }
    }
}

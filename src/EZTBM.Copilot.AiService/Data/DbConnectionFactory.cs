using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using System.Data;
using System.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace EZTBM.Copilot.AiService.Data
{

public interface IDbConnectionFactory
{
    IDbConnection Create();
}

/// <summary>
/// Simple factory wrapping the connection string from configuration (key "ConnectionStrings:EztbmCopilot").
/// No pooling/lifetime tricks here; callers own disposal of the returned connection.
/// </summary>
public class DbConnectionFactory : IDbConnectionFactory
{
    private readonly string _connectionString;

    public DbConnectionFactory(IConfiguration configuration)
        : this(configuration.GetConnectionString("EztbmCopilot")
               ?? throw new InvalidOperationException("Missing ConnectionStrings:EztbmCopilot"))
    {
    }

    public DbConnectionFactory(string connectionString)
    {
        _connectionString = connectionString;
    }

    public IDbConnection Create() => new SqlConnection(_connectionString);
}
}

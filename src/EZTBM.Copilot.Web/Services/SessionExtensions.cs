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

using Newtonsoft.Json.Linq;
using EZTBM.Copilot.Web.Models;

using Newtonsoft.Json;

namespace EZTBM.Copilot.Web.Services
{

/// <summary>ISession only stores strings/ints/byte[] natively, so SessionUserInfo round-trips as JSON.</summary>
public static class SessionExtensions
{
    private const string UserInfoKey = "UserInfo";

    public static void SetUserInfo(this ISession session, SessionUserInfo info)
    {
        session.SetInt32("UserId", info.UserId);
        session.SetString(UserInfoKey, JsonConvert.SerializeObject(info));
    }

    public static SessionUserInfo GetUserInfo(this ISession session)
    {
        var json = session.GetString(UserInfoKey);
        return json is null ? null : JsonConvert.DeserializeObject<SessionUserInfo>(json);
    }
}
}

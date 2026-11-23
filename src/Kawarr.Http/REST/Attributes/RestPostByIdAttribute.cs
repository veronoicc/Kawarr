using System;
using Microsoft.AspNetCore.Mvc;

namespace Kawarr.Http.REST.Attributes
{
    [AttributeUsage(AttributeTargets.Method)]
    public class RestPostByIdAttribute : HttpPostAttribute
    {
    }
}

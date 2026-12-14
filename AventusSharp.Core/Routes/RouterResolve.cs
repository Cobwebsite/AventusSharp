namespace AventusSharp.Routes
{
    public class RouterResolve
    {
        public RouteInfo RouteInfo { get; set; }

        public object?[] Params { get; set; }

        internal AventusSharp.Tools.IWithError? BodyError { get; set; }

        internal Request.RouterBody? Body { get; set; }

        public RouterResolve(RouteInfo routeInfo, object?[] @params)
        {
            RouteInfo = routeInfo;
            Params = @params;
        }
    }
}

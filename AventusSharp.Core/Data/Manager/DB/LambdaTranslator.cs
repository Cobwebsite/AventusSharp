using AventusSharp.Data.Attributes;
using AventusSharp.Data.Storage.Default;
using AventusSharp.Data.Storage.Default.TableMember;
using AventusSharp.Tools;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using Nullable = System.Nullable;

namespace AventusSharp.Data.Manager.DB
{
    public interface ILambdaTranslatable
    {
        public bool ReplaceWhereByParameters { get; }
        public IDBStorage Storage { get; }
        public Dictionary<string, ParamsInfo> WhereParamsInfo { get; }
        public Dictionary<string, DatabaseBuilderInfo> InfoByPath { get; }

        public LambdaIncludeResult LambdaInclude(LambdaExpression lambdaExpression, List<LambdaExpression>? fields, bool addToMembers, List<IScope>? scopes);
        public LambdaIncludeResult LambdaInclude(List<LambdaStep> lambdaParts, List<LambdaExpression>? fields, bool addToMembers, List<IScope>? scopes);
    }

    public class LambdaStep
    {
        public static List<LambdaStep> Create(List<string> paths, List<Type> types)
        {
            List<LambdaStep> steps = new List<LambdaStep>();
            for (int i = 0; i < paths.Count; i++)
            {
                steps.Add(new LambdaStep()
                {
                    Name = paths[i],
                    Type = types[i]
                });
            }
            return steps;
        }
        public required string Name { get; set; }
        public required Type Type { get; set; }
        public List<WhereGroupFctSqlEnum>? Transformators { get; set; }
    }

    public class LambdaTranslator
    {
        public static Type ExtractType(MethodCallExpression node)
        {
            Type? onType = node.Object?.Type;
            if (onType != null) return onType;

            if (node.Arguments.Count > 0)
            {
                return node.Arguments[0].Type;
            }
            throw new Exception("Impossible to extract type");
        }
        public static string ExtractName<T, X>(Expression<Func<T, X>> expression)
        {
            if (expression is LambdaExpression lambdaExpression)
            {
                Expression? exp = lambdaExpression.Body;
                if (lambdaExpression.Body is UnaryExpression convertExpression)
                {
                    exp = convertExpression.Operand;
                }


                if (exp is MemberExpression memberExpression)
                {
                    return memberExpression.Member.Name;
                }
            }

            throw new Exception("Impossible to extract Name");
        }

        public static List<string> ExtractNames(LambdaExpression lambdaExpression)
        {
            Expression? exp = lambdaExpression.Body;
            List<string> names = new List<string>();

            if (lambdaExpression.Body is UnaryExpression convertExpression)
            {
                exp = convertExpression.Operand;
            }
            while (exp is MemberExpression memberExpression)
            {
                names.Insert(0, memberExpression.Member.Name);
                exp = memberExpression.Expression;
                if (exp is UnaryExpression convertExpression2)
                {
                    exp = convertExpression2.Operand;
                }
            }
            return names;
        }
        public static List<LambdaStep> ExtractPart(LambdaExpression lambdaExpression)
        {
            Expression? exp = lambdaExpression.Body;
            List<LambdaStep> result = new List<LambdaStep>();

            if (lambdaExpression.Body is UnaryExpression convertExpression)
            {
                exp = convertExpression.Operand;
            }

            while (exp != null)
            {
                bool hasFound = false;
                List<WhereGroupFctSqlEnum>? transformators = null;
                while (exp is MethodCallExpression callExpression)
                {
                    hasFound = true;
                    WhereGroupFctSqlEnum? _fct = LambdaTranslator.GetFctSql(callExpression);
                    if (_fct is WhereGroupFctSqlEnum fct)
                    {
                        if (transformators == null) transformators = new();
                        transformators.Add(fct);
                    }
                    else
                    {
                        throw new NotImplementedException("Can't find a method for " + callExpression.Method.Name + " on type " + LambdaTranslator.ExtractType(callExpression));
                    }
                    if (callExpression.Object != null)
                    {
                        exp = callExpression.Object;
                    }
                    else if (callExpression.Arguments.Count > 0)
                    {
                        exp = callExpression.Arguments[0];
                    }
                    else
                    {
                        exp = null;
                    }
                }

                if (exp is UnaryExpression convertExpression3)
                {
                    exp = convertExpression3.Operand;
                }

                while (exp is MemberExpression memberExpression)
                {
                    hasFound = true;
                    Type? type = memberExpression.Type;
                    if (type == null)
                        throw new Exception("The lambda expression has a null type inside => impossible");
                    result.Insert(0, new()
                    {
                        Name = memberExpression.Member.Name,
                        Type = type,
                        Transformators = transformators
                    });
                    exp = memberExpression.Expression;
                    if (exp is UnaryExpression convertExpression2)
                    {
                        exp = convertExpression2.Operand;
                    }
                }

                if (!hasFound)
                {
                    exp = null;
                }
            }

            return result;
        }
        public static LambdaExpression MergePart<T>(List<LambdaStep> steps)
        {
            ParameterExpression parameter = Expression.Parameter(typeof(T), "p");
            Expression current = parameter;

            foreach (var step in steps)
            {
                current = Expression.PropertyOrField(current, step.Name);
            }

            return Expression.Lambda(current, parameter);
        }
        public static LambdaExpression LambdaMerge(LambdaExpression baseExpression, LambdaExpression fieldExpression)
        {
            Expression baseBody = baseExpression.Body;

            if (baseBody is UnaryExpression unary) baseBody = unary.Operand;

            ParameterReplacer parameterReplacer = new ParameterReplacer(fieldExpression.Parameters[0], baseBody);
            Expression newBody = parameterReplacer.Visit(fieldExpression.Body);

            return Expression.Lambda(newBody, baseExpression.Parameters);
        }
        public static List<DataMemberInfo> ExtractMembers(LambdaExpression lambdaExpression)
        {
            Expression? exp = lambdaExpression.Body;
            List<DataMemberInfo> result = new List<DataMemberInfo>();

            if (lambdaExpression.Body is UnaryExpression convertExpression)
            {
                exp = convertExpression.Operand;
            }

            while (exp != null)
            {
                bool hasFound = false;
                List<WhereGroupFctSqlEnum>? transformators = null;
                while (exp is MethodCallExpression callExpression)
                {
                    hasFound = true;
                    WhereGroupFctSqlEnum? _fct = LambdaTranslator.GetFctSql(callExpression);
                    if (_fct is WhereGroupFctSqlEnum fct)
                    {
                        if (transformators == null) transformators = new();
                        transformators.Add(fct);
                    }
                    else
                    {
                        throw new NotImplementedException("Can't find a method for " + callExpression.Method.Name + " on type " + LambdaTranslator.ExtractType(callExpression));
                    }
                    if (callExpression.Object != null)
                    {
                        exp = callExpression.Object;
                    }
                    else if (callExpression.Arguments.Count > 0)
                    {
                        exp = callExpression.Arguments[0];
                    }
                    else
                    {
                        exp = null;
                    }
                }

                if (exp is UnaryExpression convertExpression3)
                {
                    exp = convertExpression3.Operand;
                }

                while (exp is MemberExpression memberExpression)
                {
                    hasFound = true;

                    result.Insert(0, new(memberExpression.Member));
                    exp = memberExpression.Expression;
                    if (exp is UnaryExpression convertExpression2)
                    {
                        exp = convertExpression2.Operand;
                    }
                }

                if (!hasFound)
                {
                    exp = null;
                }
            }

            return result;
        }

        public static WhereGroupFctSqlEnum? GetFctSql(MethodCallExpression node)
        {
            string methodName = node.Method.Name;
            Type onType = ExtractType(node);

            WhereGroupFctSqlEnum? fctSql = null;

            List<Type> numbers = new List<Type>() { typeof(int), typeof(double), typeof(long), typeof(short), typeof(float), typeof(decimal) };

            if (numbers.Contains(onType))
            {
                if (methodName == "Abs")
                {
                    fctSql = WhereGroupFctSqlEnum.Abs;
                }
                else if (methodName == "Round")
                {
                    fctSql = WhereGroupFctSqlEnum.Round;
                }
                else if (methodName == "Floor")
                {
                    fctSql = WhereGroupFctSqlEnum.Floor;
                }
                else if (methodName == "Ceiling")
                {
                    fctSql = WhereGroupFctSqlEnum.Ceil;
                }
                else if (methodName == "Max")
                {
                    fctSql = WhereGroupFctSqlEnum.Max;
                }
                else if (methodName == "Min")
                {
                    fctSql = WhereGroupFctSqlEnum.Min;
                }
            }
            else if (onType == typeof(string))
            {
                if (methodName == "ToLower")
                {
                    fctSql = WhereGroupFctSqlEnum.ToLower;
                }
                else if (methodName == "ToUpper")
                {
                    fctSql = WhereGroupFctSqlEnum.ToUpper;
                }
            }
            else if (onType == typeof(DateTime) || onType == typeof(Datetime))
            {
                if (methodName == "DateOnly")
                {
                    fctSql = WhereGroupFctSqlEnum.Date;
                }
            }
            return fctSql;

        }

    }
    public class TranslateResult
    {
        public required List<IWhereRootGroup> Wheres { get; set; }
        public required bool IsExternal { get; set; }
    }
    public class LambdaTranslator<T> : ExpressionVisitor
    {
        internal Dictionary<string, object>? ScopeParameters { get; init; }
        private static List<Type> _dateTypes = new List<Type>() { typeof(DateTime), typeof(Datetime), typeof(Date) };
        public List<string> paths = new();
        public List<WhereGroupFctSqlEnum> sqlFcts = new();
        public bool alreadyAdded = false;
        public List<Type> types = new();
        private readonly ILambdaTranslatable databaseBuilder;
        private readonly List<DataMemberInfo> variableAccess = new();

        private List<IWhereRootGroup> queryGroups = new();
        private List<IWhereRootGroup> queryGroupsBase = new();
        private IWhereRootGroup? currentGroup;
        private bool onParameter = false;
        private WhereGroupFctEnum fctMethodCall = WhereGroupFctEnum.None;
        private List<Expression?> tree = new List<Expression?>();

        private bool nextGroupNegate = false;
        private bool translatingNullableContains = false;
        private bool isExternal = false;

        private bool canSimplify
        {
            get
            {
                return false;
                // return !databaseBuilder.ReplaceWhereByParameters;
            }
        }
        private Expression? parentExpression
        {
            get
            {
                return tree.Count > 1 ? tree[tree.Count - 2] : null;
            }
        }

        public LambdaTranslator(ILambdaTranslatable databaseQueryBuilder)
        {
            this.databaseBuilder = databaseQueryBuilder;
        }

        private void AddToParentGroup(IWhereGroup item)
        {
            if (currentGroup is WhereGroup whereGroup)
                whereGroup.Groups.Add(item);
        }

        private void AddToParentGroupCheckBool(IWhereGroup item)
        {
            if (currentGroup is WhereGroup whereGroup)
            {
                if (whereGroup.Groups.Count > 0 && whereGroup.Groups[0] is WhereGroupSingleBool singleBool)
                {
                    WhereGroupField field = new(singleBool.Alias, singleBool.TableMemberInfo);
                    whereGroup.Groups.RemoveAt(0);
                    whereGroup.Groups.Insert(0, field);
                }
                whereGroup.Groups.Add(item);
            }

        }

        public TranslateResult Translate(Expression expression)
        {
            isExternal = false;
            queryGroups = new List<IWhereRootGroup>();
            queryGroupsBase = new List<IWhereRootGroup>();
            expression = new InvocationExpander().Visit(expression)!;
            expression = new NullableMemberNormalizer().Visit(expression)!;
            Visit(expression);

            return new TranslateResult()
            {
                IsExternal = isExternal,
                Wheres = queryGroupsBase
            };
        }

        private sealed class InvocationExpander : ExpressionVisitor
        {
            protected override Expression VisitInvocation(InvocationExpression node)
            {
                Expression target = Visit(node.Expression)!;
                if (target is not LambdaExpression lambda)
                {
                    return base.VisitInvocation(node);
                }

                Expression body = lambda.Body;
                for (int i = 0; i < lambda.Parameters.Count; i++)
                {
                    body = new ParameterReplacer(
                        lambda.Parameters[i],
                        Visit(node.Arguments[i])!).Visit(body)!;
                }
                return Visit(body);
            }
        }

        private sealed class NullableMemberNormalizer : ExpressionVisitor
        {
            protected override Expression VisitMember(MemberExpression node)
            {
                Expression? sourceExpression = node.Expression;
                if (sourceExpression == null)
                    return base.VisitMember(node);

                Type? underlyingType = System.Nullable.GetUnderlyingType(sourceExpression.Type);
                if (underlyingType == null)
                    return base.VisitMember(node);

                Expression nullableExpression = Visit(sourceExpression)!;
                if (node.Member.Name == nameof(System.Nullable<int>.HasValue))
                {
                    return Expression.NotEqual(
                        nullableExpression,
                        Expression.Constant(null, sourceExpression.Type));
                }
                if (node.Member.Name == nameof(System.Nullable<int>.Value))
                {
                    return Expression.Convert(nullableExpression, underlyingType);
                }
                return base.VisitMember(node);
            }
        }

        [return: NotNullIfNotNull("node")]
        public override Expression? Visit(Expression? node)
        {
            tree.Add(node);
            Expression? result = base.Visit(node);
            tree.RemoveAt(tree.Count - 1);
            return result;
        }

        protected override Expression VisitUnary(UnaryExpression u)
        {
            switch (u.NodeType)
            {
                case ExpressionType.Not:
                    if (currentGroup is WhereGroup whereGroup)
                        whereGroup.Groups.Add(new WhereGroupFct(WhereGroupFctEnum.Not));
                    else
                        nextGroupNegate = true;
                    Visit(u.Operand);
                    break;
                case ExpressionType.Convert:
                    Visit(u.Operand);
                    break;
                default:
                    throw new NotSupportedException(string.Format("The unary operator '{0}' is not supported", u.NodeType));
            }

            return u;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            onParameter = true;
            return base.VisitParameter(node);
        }

        protected override Expression VisitBinary(BinaryExpression b)
        {
            if (b.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                && (GetDirectQueryMember(b.Left) as ITableMemberInfoSqlLinkSingle
                    ?? GetDirectQueryMember(b.Right) as ITableMemberInfoSqlLinkSingle)?.TableLinked is { } linked
                && linked.KeyMembers.Count > 1
                && b.Left.Type == b.Right.Type
                && b.Left is not ConstantExpression { Value: null }
                && b.Right is not ConstantExpression { Value: null })
            {
                Expression? comparison = null;
                foreach (var key in linked.KeyMembers)
                {
                    var left = Expression.PropertyOrField(b.Left, key.Name);
                    var right = Expression.PropertyOrField(b.Right, key.Name);
                    var part = Expression.MakeBinary(b.NodeType, left, right);
                    comparison = comparison == null ? part : b.NodeType == ExpressionType.Equal
                        ? Expression.AndAlso(comparison, part)
                        : Expression.OrElse(comparison, part);
                }
                return Visit(comparison!);
            }

            IWhereRootGroup? currentGroupSave = currentGroup;
            WhereGroup newGroup = new();
            AddToParentGroup(newGroup);
            currentGroup = newGroup;
            if (nextGroupNegate)
            {
                currentGroup.negate = true;
                nextGroupNegate = false;
            }
            if (queryGroups.Count == 0)
            {
                queryGroupsBase.Add(newGroup);
            }
            queryGroups.Add(newGroup);

            TableMemberInfoSql? rightMember =
                GetDirectQueryMember(b.Right);
            if (rightMember?.HasQueryTransform == true
                && IsReversibleComparison(b.NodeType))
            {
                Visit(b.Right);
                AddToParentGroupCheckBool(new WhereGroupFct(
                    ReverseComparison(b.NodeType)));

                if (!databaseBuilder.ReplaceWhereByParameters
                    && TryEvaluateValue(b.Left, out object? leftQueryValue))
                {
                    object? sqlValue =
                        rightMember.TransformQueryValue(leftQueryValue);
                    Visit(Expression.Constant(sqlValue));
                }
                else
                {
                    Visit(b.Left);
                }

                if (databaseBuilder.ReplaceWhereByParameters
                    && currentGroup is WhereGroup reversedParameterGroup
                    && reversedParameterGroup.Groups.LastOrDefault()
                        is WhereGroupConstantParameter reversedParameter)
                {
                    databaseBuilder.WhereParamsInfo[reversedParameter.Value]
                        .SetQueryTransform(rightMember);
                }

                queryGroups.RemoveAt(queryGroups.Count - 1);
                currentGroup = queryGroups.LastOrDefault();
                return b;
            }


            bool canSimplifyFct = false;
            Expression leftResult = Visit(b.Left);
            TableMemberInfoSql? leftMember =
                GetFieldMember(currentGroup);

            switch (b.NodeType)
            {
                case ExpressionType.And:
                case ExpressionType.AndAlso:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.And));
                    break;
                case ExpressionType.Or:
                case ExpressionType.OrElse:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.Or));
                    break;
                case ExpressionType.Equal:
                    AddToParentGroupCheckBool(new WhereGroupFct(WhereGroupFctEnum.Equal));
                    break;
                case ExpressionType.NotEqual:
                    AddToParentGroupCheckBool(new WhereGroupFct(WhereGroupFctEnum.NotEqual));
                    break;
                case ExpressionType.LessThan:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.LessThan));
                    break;
                case ExpressionType.LessThanOrEqual:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.LessThanOrEqual));
                    break;
                case ExpressionType.GreaterThan:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.GreaterThan));
                    break;
                case ExpressionType.GreaterThanOrEqual:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.GreaterThanOrEqual));
                    break;
                case ExpressionType.Add:
                case ExpressionType.AddChecked:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.Add));
                    canSimplifyFct = true;
                    break;
                case ExpressionType.Subtract:
                case ExpressionType.SubtractChecked:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.Subtract));
                    canSimplifyFct = true;
                    break;
                case ExpressionType.Multiply:
                case ExpressionType.MultiplyChecked:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.Multiply));
                    canSimplifyFct = true;
                    break;
                case ExpressionType.Divide:
                    AddToParentGroup(new WhereGroupFct(WhereGroupFctEnum.Divide));
                    canSimplifyFct = true;
                    break;
                default:
                    throw new NotSupportedException(string.Format("The binary operator '{0}' is not supported", b.NodeType));
            }

            Expression rightResult;
            if (!databaseBuilder.ReplaceWhereByParameters
                && leftMember?.HasQueryTransform == true
                && TryEvaluateValue(b.Right, out object? queryValue))
            {
                object? sqlValue = leftMember.TransformQueryValue(queryValue);
                Visit(Expression.Constant(sqlValue));
                rightResult = b.Right;
            }
            else if (IsCharMember(b.Left) && TryGetCharConstant(b.Right, out char character))
            {
                AddToParentGroup(new WhereGroupConstantString(character.ToString()));
                rightResult = b.Right;
            }
            else if (TryGetEnumMemberType(b.Left, out Type? enumType)
                && TryGetEnumConstant(b.Right, enumType, out string? enumValue))
            {
                AddToParentGroup(new WhereGroupConstantString(enumValue));
                rightResult = b.Right;
            }
            else
            {
                rightResult = Visit(b.Right);
            }

            if (leftMember?.HasQueryTransform == true
                && currentGroup is WhereGroup parameterGroup
                && parameterGroup.Groups.LastOrDefault()
                    is WhereGroupConstantParameter parameter)
            {
                databaseBuilder.WhereParamsInfo[parameter.Value]
                    .SetQueryTransform(leftMember);
            }

            if (canSimplify && canSimplifyFct && leftResult is ConstantExpression cLeft && rightResult is ConstantExpression cRight)
            {
                LambdaExpression lambda = Expression.Lambda(b.Update(cLeft, b.Conversion, cRight));
                object? value = lambda.Compile().DynamicInvoke();
                if (currentGroupSave is WhereGroup whereGroupSave)
                {
                    whereGroupSave.Groups.Remove(newGroup);
                    queryGroupsBase.Remove(newGroup);
                    queryGroups.Remove(newGroup);
                }
                currentGroup = currentGroupSave;
                var cst = Expression.Constant(value, b.Type);
                Visit(cst);
                return cst;
            }

            queryGroups.RemoveAt(queryGroups.Count - 1);
            currentGroup = queryGroups.LastOrDefault();

            return b;
        }

        private TableMemberInfoSql? GetDirectQueryMember(
            Expression expression)
        {
            while (expression is UnaryExpression unary
                && unary.NodeType is ExpressionType.Convert
                    or ExpressionType.ConvertChecked)
            {
                expression = unary.Operand;
            }
            if (expression is not MemberExpression member
                || member.Expression is not ParameterExpression)
            {
                return null;
            }
            return databaseBuilder.Storage.GetTableInfo(typeof(T))?
                .Members
                .FirstOrDefault(item => item.Name == member.Member.Name);
        }

        private static bool IsReversibleComparison(ExpressionType type) =>
            type is ExpressionType.Equal
                or ExpressionType.NotEqual
                or ExpressionType.LessThan
                or ExpressionType.LessThanOrEqual
                or ExpressionType.GreaterThan
                or ExpressionType.GreaterThanOrEqual;

        private static WhereGroupFctEnum ReverseComparison(
            ExpressionType type) =>
            type switch
            {
                ExpressionType.Equal => WhereGroupFctEnum.Equal,
                ExpressionType.NotEqual => WhereGroupFctEnum.NotEqual,
                ExpressionType.LessThan => WhereGroupFctEnum.GreaterThan,
                ExpressionType.LessThanOrEqual =>
                    WhereGroupFctEnum.GreaterThanOrEqual,
                ExpressionType.GreaterThan => WhereGroupFctEnum.LessThan,
                ExpressionType.GreaterThanOrEqual =>
                    WhereGroupFctEnum.LessThanOrEqual,
                _ => throw new NotSupportedException(
                    $"The binary operator '{type}' cannot be reversed")
            };

        private static TableMemberInfoSql? GetFieldMember(
            IWhereRootGroup? group)
        {
            if (group is not WhereGroup whereGroup)
            {
                return null;
            }
            return whereGroup.Groups
                .Select(item => item switch
                {
                    WhereGroupField field => field.TableMemberInfo,
                    WhereGroupSingleBool single => single.TableMemberInfo,
                    _ => null
                })
                .FirstOrDefault(member => member != null);
        }

        private static bool TryEvaluateValue(
            Expression expression,
            out object? value)
        {
            if (ContainsParameter(expression))
            {
                value = null;
                return false;
            }
            try
            {
                value = Expression.Lambda(expression)
                    .Compile()
                    .DynamicInvoke();
                return true;
            }
            catch
            {
                value = null;
                return false;
            }
        }

        private static bool ContainsParameter(Expression expression)
        {
            ParameterDetector detector = new();
            detector.Visit(expression);
            return detector.Found;
        }

        private sealed class ParameterDetector : ExpressionVisitor
        {
            public bool Found { get; private set; }

            protected override Expression VisitParameter(
                ParameterExpression node)
            {
                Found = true;
                return node;
            }
        }

        private static bool IsCharMember(Expression expression)
        {
            while (expression is UnaryExpression unary
                && (unary.NodeType == ExpressionType.Convert
                    || unary.NodeType == ExpressionType.ConvertChecked))
            {
                expression = unary.Operand;
            }

            return expression is MemberExpression member && member.Type == typeof(char);
        }

        private static bool TryGetEnumMemberType(Expression expression, out Type enumType)
        {
            while (expression is UnaryExpression unary
                && (unary.NodeType == ExpressionType.Convert
                    || unary.NodeType == ExpressionType.ConvertChecked))
            {
                expression = unary.Operand;
            }

            if (expression is not MemberExpression member)
            {
                enumType = typeof(object);
                return false;
            }

            Type memberType = System.Nullable.GetUnderlyingType(member.Type) ?? member.Type;
            enumType = memberType;
            return memberType.IsEnum;
        }

        private static bool TryGetCharConstant(Expression expression, out char value)
        {
            while (expression is UnaryExpression unary
                && (unary.NodeType == ExpressionType.Convert
                    || unary.NodeType == ExpressionType.ConvertChecked))
            {
                expression = unary.Operand;
            }

            if (expression is ConstantExpression constant)
            {
                if (constant.Value is char character)
                {
                    value = character;
                    return true;
                }
                if (constant.Value is int number && number is >= char.MinValue and <= char.MaxValue)
                {
                    value = (char)number;
                    return true;
                }
            }

            value = default;
            return false;
        }

        private bool TryGetEnumConstant(
            Expression expression,
            Type enumType,
            out string value)
        {
            while (expression is UnaryExpression unary
                && (unary.NodeType == ExpressionType.Convert
                    || unary.NodeType == ExpressionType.ConvertChecked))
            {
                expression = unary.Operand;
            }

            if ((!databaseBuilder.ReplaceWhereByParameters || expression is ConstantExpression)
                && TryEvaluateValue(expression, out object? evaluated)
                && evaluated != null)
            {
                if (evaluated.GetType().IsEnum)
                {
                    value = evaluated.ToString()!;
                    return true;
                }
                if (evaluated is IConvertible)
                {
                    try
                    {
                        value = Enum.ToObject(enumType, evaluated).ToString()!;
                        return true;
                    }
                    catch
                    {
                    }
                }
            }

            value = "";
            return false;
        }

        protected override Expression VisitConstant(ConstantExpression c)
        {
            IQueryable? q = c.Value as IQueryable;
            if (q == null && c.Value == null)
            {
                AddToParentGroup(new WhereGroupConstantNull());
            }
            if (q == null && c.Value != null)
            {
                TypeCode code = Type.GetTypeCode(c.Value.GetType());
                switch (code)
                {
                    case TypeCode.Boolean:
                        AddToParentGroup(new WhereGroupConstantBool((bool)c.Value));
                        break;

                    case TypeCode.String:
                        AddToParentGroup(new WhereGroupConstantString((string)c.Value));
                        break;

                    case TypeCode.Char:
                        AddToParentGroup(new WhereGroupConstantString(c.Value.ToString()!));
                        break;

                    case TypeCode.DateTime:
                        AddToParentGroup(new WhereGroupConstantDateTime((DateTime)c.Value));
                        break;

                    case TypeCode.Object:
                        if (c.Value.GetType().GetInterfaces().Contains(typeof(IList)))
                        {
                            IList list = (IList)c.Value;
                            List<string?> tupple = new();
                            foreach (object o in list)
                            {
                                if (o.IsNumber())
                                {
                                    tupple.Add(o.ToString());
                                }
                                else
                                {
                                    tupple.Add("'" + o.ToString()?.Replace("'", "''") + "'");
                                }
                            }
                            if (tupple.Count == 0)
                            {
                                tupple.Add("''");
                            }
                            string valueTxt = "(" + string.Join(",", tupple) + ")";
                            AddToParentGroup(new WhereGroupConstantOther(valueTxt));
                            break;
                        }
                        else if (c.Value is Datetime datetime)
                        {
                            AddToParentGroup(new WhereGroupConstantString(datetime.ToString()));
                            break;
                        }
                        else if (c.Value is Date date)
                        {
                            AddToParentGroup(new WhereGroupConstantString(date.ToString()));
                            break;
                        }
                        else if (c.Value is Guid guid)
                        {
                            AddToParentGroup(new WhereGroupConstantString(guid.ToString("D")));
                            break;
                        }
                        else if (c.Value is TimeSpan time)
                        {
                            AddToParentGroup(new WhereGroupConstantString(time.ToString("c")));
                            break;
                        }
                        else if (c.Value is TimeOnly time2)
                        {
                            string format = time2.Ticks % TimeSpan.TicksPerSecond == 0
                                ? "HH:mm:ss"
                                : "HH:mm:ss.fffffff";
                            AddToParentGroup(new WhereGroupConstantString(
                                time2.ToString(format, CultureInfo.InvariantCulture)));
                            break;
                        }
                        throw new NotSupportedException(string.Format("The constant for '{0}' is not supported", c.Value));

                    default:
                        string value = System.Convert.ToString(c.Value, CultureInfo.InvariantCulture) ?? "";
                        AddToParentGroup(new WhereGroupConstantOther(value));
                        break;
                }
            }

            return c;
        }

        protected override Expression VisitMember(MemberExpression m)
        {
            bool isBase = types.Count == 0;
            if (isBase)
            {
                alreadyAdded = false;
                Expression? _m = m;
                onParameter = false;
                while (_m is MemberExpression me)
                {
                    if (me.Expression is ParameterExpression)
                    {
                        onParameter = true;
                        break;
                    }
                    _m = me.Expression;
                }

                if (!onParameter && canSimplify)
                {
                    LambdaExpression lambda = Expression.Lambda(m);
                    ConstantExpression cst = Expression.Constant(lambda.Compile().DynamicInvoke(), m.Type);
                    Visit(cst);
                    return cst;
                }
            }
            if (_dateTypes.Contains(m.Type))
            {
                if (paths.Count > 0)
                {
                    WhereGroupFctSqlEnum? fct = null;
                    if (paths[0] == "Year") fct = WhereGroupFctSqlEnum.Year;
                    else if (paths[0] == "Month") fct = WhereGroupFctSqlEnum.Month;
                    else if (paths[0] == "Day") fct = WhereGroupFctSqlEnum.Day;
                    else if (paths[0] == "Hour") fct = WhereGroupFctSqlEnum.Hour;
                    else if (paths[0] == "Minute") fct = WhereGroupFctSqlEnum.Minute;
                    else if (paths[0] == "Second") fct = WhereGroupFctSqlEnum.Second;

                    if (fct is WhereGroupFctSqlEnum realFct)
                    {
                        paths.RemoveAt(0);
                        types.RemoveAt(0);
                        isBase = types.Count == 0;
                        sqlFcts.Insert(0, realFct);
                    }
                }
            }

            paths.Insert(0, m.Member.Name);
            types.Insert(0, m.Type);

            if (m.Expression != null)
            {
                if (m.Expression is ConstantExpression cst)
                {
                    object? container = cst.Value;
                    DataMemberInfo? memberInfo;

                    if ((memberInfo = DataMemberInfo.Create(m.Member)) != null)
                    {
                        if (container != null)
                        {
                            object? value = memberInfo.GetValue(container);

                            if (isBase)
                            {
                                if (databaseBuilder.ReplaceWhereByParameters && (ScopeParameters == null || value != null))
                                {
                                    variableAccess.Add(memberInfo);
                                    SetInfoToQueryBuilder(value);
                                }
                                else
                                {
                                    Visit(Expression.Constant(value));
                                }
                            }
                            else
                            {
                                variableAccess.Add(memberInfo);
                                return Expression.Constant(value);
                            }
                        }
                        else
                        {
                            throw new Exception("Can't parse the full object because of null value found.");
                        }
                    }
                    else
                    {
                        Visit(m.Expression);
                    }
                }
                else
                {
                    Expression result = Visit(m.Expression);
                    if (isBase && alreadyAdded)
                    {
                        isBase = false;
                    }
                    if (result is ConstantExpression cstExpression)
                    {
                        DataMemberInfo? memberInfo;
                        if ((memberInfo = DataMemberInfo.Create(m.Member)) != null)
                        {
                            if (cstExpression.Value != null)
                            {
                                object? value = memberInfo.GetValue(cstExpression.Value);
                                if (isBase)
                                {
                                    if (databaseBuilder.ReplaceWhereByParameters && (ScopeParameters == null || value != null))
                                    {
                                        variableAccess.Add(memberInfo);
                                        SetInfoToQueryBuilder(value);
                                    }
                                    else
                                    {
                                        Visit(Expression.Constant(value));
                                    }
                                }
                                else
                                {
                                    variableAccess.Add(memberInfo);
                                    return Expression.Constant(value);
                                }
                            }
                            else
                            {
                                throw new Exception("Can't parse the full object because of null value found.");
                            }
                        }
                    }
                }
            }
            if (isBase)
            {
                if (onParameter)
                {
                    List<LambdaStep> steps = LambdaStep.Create(paths, types);
                    LambdaIncludeResult lambdaResult = databaseBuilder.LambdaInclude(steps, null, false, null);
                    if (lambdaResult.IsExternal)
                    {
                        isExternal = true;
                    }
                    else
                    {
                        string fullPath = string.Join(".", paths.SkipLast(1));
                        KeyValuePair<TableMemberInfoSql?, string> memberInfo = databaseBuilder.InfoByPath[fullPath].GetTableMemberInfoAndAlias(m.Member.Name);
                        if (memberInfo.Key != null)
                        {
                            foreach (WhereGroupFctSqlEnum sqlFct in sqlFcts)
                            {
                                AddToParentGroup(new WhereGroupFctSql(sqlFct));
                                WhereGroup newGroup = new();
                                AddToParentGroup(newGroup);
                                currentGroup = newGroup;
                                queryGroups.Add(newGroup);
                            }
                            WhereGroupField field = new(memberInfo.Value, memberInfo.Key);
                            if (memberInfo.Key.MemberType == typeof(bool) && fctMethodCall != WhereGroupFctEnum.ListContains)
                            {
                                WhereGroupSingleBool newGroup = new(memberInfo.Value, memberInfo.Key);
                                if (nextGroupNegate)
                                {
                                    newGroup.negate = true;
                                    nextGroupNegate = false;
                                }
                                if (queryGroups.Count == 0)
                                {
                                    queryGroupsBase.Add(newGroup);
                                }
                                else
                                {
                                    AddToParentGroup(newGroup);
                                }
                            }
                            else
                            {
                                AddToParentGroup(field);
                            }
                            foreach (WhereGroupFctSqlEnum sqlFct in sqlFcts)
                            {
                                queryGroups.RemoveAt(queryGroups.Count - 1);
                                currentGroup = queryGroups.LastOrDefault();
                            }
                        }
                    }
                }
                paths.Clear();
                types.Clear();
                sqlFcts.Clear();
                variableAccess.Clear();
                alreadyAdded = true;
            }
            return m;

            throw new NotSupportedException(string.Format("The member '{0}' is not supported", m.Member.Name));
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (canSimplify)
            {
                IWhereRootGroup? currentGroupSave = currentGroup;
                WhereGroup newGroupTemp = new();
                AddToParentGroup(newGroupTemp);
                currentGroup = newGroupTemp;
                if (queryGroups.Count == 0)
                {
                    queryGroupsBase.Add(newGroupTemp);
                }
                queryGroups.Add(newGroupTemp);

                Expression? resultTemp = Visit(node.Object);

                if (currentGroupSave is WhereGroup whereGroupSave)
                {
                    whereGroupSave.Groups.Remove(newGroupTemp);
                    queryGroupsBase.Remove(newGroupTemp);
                    queryGroups.Remove(newGroupTemp);
                }
                currentGroup = currentGroupSave;

                if (resultTemp is ConstantExpression)
                {
                    bool isAllCst = true;
                    List<Expression> arguments = new();
                    foreach (Expression argument in node.Arguments)
                    {
                        Expression argumentTemp = Visit(argument);
                        if (!(argumentTemp is ConstantExpression cArgument))
                        {
                            isAllCst = false;
                            break;
                        }
                        else
                        {
                            arguments.Add(cArgument);
                        }
                    }

                    if (isAllCst)
                    {
                        LambdaExpression lambda = Expression.Lambda(node.Update(resultTemp, arguments.ToArray()));
                        object? value = lambda.Compile().DynamicInvoke();
                        ConstantExpression cst = Expression.Constant(value, node.Type);
                        Visit(cst);
                        return cst;
                    }
                }
            }



            if (
                node.Method.Name == "GetValueOrDefault" &&
                node.Method.DeclaringType?.IsGenericType == true &&
                node.Method.DeclaringType.GetGenericTypeDefinition() == typeof(Nullable<>)
            )
            {
                WhereGroup coalesce = new();
                AddToParentGroup(coalesce);
                if (queryGroups.Count == 0) queryGroupsBase.Add(coalesce);
                queryGroups.Add(coalesce);
                currentGroup = coalesce;
                AddToParentGroup(new WhereGroupFctSql(WhereGroupFctSqlEnum.Coalesce));

                WhereGroup arguments = new();
                AddToParentGroup(arguments);
                queryGroups.Add(arguments);
                currentGroup = arguments;
                Visit(node.Object);
                AddToParentGroup(new WhereGroupConstantOther(", "));
                Expression defaultValue = node.Arguments.Count > 0 ? node.Arguments[0] : Expression.Constant(Activator.CreateInstance(node.Type), node.Type);
                Visit(defaultValue);

                queryGroups.RemoveAt(queryGroups.Count - 1);
                queryGroups.RemoveAt(queryGroups.Count - 1);
                currentGroup = queryGroups.LastOrDefault();
                return node;
            }

            // allow contains null
            if (
                node.Method.Name == "Contains" &&
                node.Object != null &&
                node.Arguments.Count == 1 &&
                !databaseBuilder.ReplaceWhereByParameters &&
                !translatingNullableContains &&
                Nullable.GetUnderlyingType(node.Arguments[0].Type) != null &&
                TryEvaluateValue(node.Object, out object? collection) &&
                collection is IList nullableValues &&
                nullableValues.Cast<object?>().Any(value => value == null))
            {
                IList nonNullValues = (IList)Activator.CreateInstance(collection.GetType())!;
                foreach (object? value in nullableValues)
                {
                    if (value != null)
                        nonNullValues.Add(value);
                }

                Expression isNull = Expression.Equal(node.Arguments[0], Expression.Constant(null, node.Arguments[0].Type));
                Expression predicate = isNull;

                if (nonNullValues.Count != 0)
                {
                    predicate = Expression.OrElse(Expression.Call(Expression.Constant(nonNullValues, node.Object.Type), node.Method, node.Arguments), isNull);
                }


                translatingNullableContains = true;
                try
                {
                    Visit(predicate);
                }
                finally
                {
                    translatingNullableContains = false;
                }
                return node;
            }

            // allow contains N-N
            if (node.Method.Name == "Contains" && node.Object != null && GetDirectQueryMember(node.Object) is ITableMemberInfoSqlLinkMultiple link)
            {
                if (
                    node.Arguments.Count != 1 ||
                    !TryEvaluateValue(node.Arguments[0], out object? linked) ||
                    linked is not IStorableEntity linkedItem ||
                    linkedItem.UntypedKey is int id && id <= 0 ||
                    linkedItem.UntypedKey is Guid uuid && uuid == Guid.Empty ||
                    linkedItem.UntypedKey is string text && text.Length == 0
                )
                    throw new NotSupportedException("A many-to-many Contains query requires a persisted linked item.");

                WhereGroup containsGroup = new();
                AddToParentGroup(containsGroup);
                if (nextGroupNegate)
                {
                    containsGroup.negate = true;
                    nextGroupNegate = false;
                }

                if (queryGroups.Count == 0)
                    queryGroupsBase.Add(containsGroup);

                containsGroup.Groups.Add(new WhereGroupLinkContains
                {
                    Link = link,
                    OwnerAlias = databaseBuilder.InfoByPath[""].Alias,
                    LinkedId = linkedItem.UntypedKey
                });
                return node;
            }

            string methodName = node.Method.Name;
            Expression? array = null;
            if (methodName == nameof(Enumerable.Contains)
                && (node.Arguments.Count == 2
                    || (node.Arguments.Count == 3 && node.Arguments[2] is ConstantExpression { Value: null })))
            {
                Expression source = node.Arguments[0];
                if (node.Method.DeclaringType == typeof(MemoryExtensions))
                {
                    if (source is UnaryExpression { NodeType: ExpressionType.Convert } unaryConversion)
                    {
                        source = unaryConversion.Operand;
                    }
                    else if (source is MethodCallExpression { Method.Name: "op_Implicit", Arguments.Count: 1 } methodConversion)
                    {
                        source = methodConversion.Arguments[0];
                    }
                }
                if ((node.Method.DeclaringType == typeof(Enumerable) || node.Method.DeclaringType == typeof(MemoryExtensions))
                    && source.Type.IsSZArray
                    && source.Type.GetElementType() == node.Arguments[1].Type
                    && IsListContainsElementType(node.Arguments[1].Type))
                {
                    array = source;
                }
            }
            Expression? collectionExpression = array ?? node.Object;
            Type onType = LambdaTranslator.ExtractType(node);
            WhereGroupFctEnum? fct = null;
            WhereGroupFctSqlEnum? fctSql = LambdaTranslator.GetFctSql(node);
            bool reverse = false;
            Type? nullableOnType = Nullable.GetUnderlyingType(onType);
            if (nullableOnType != null)
            {
                onType = nullableOnType;
            }
            if (onType == typeof(string))
            {
                if (methodName == "StartsWith")
                {
                    fct = WhereGroupFctEnum.StartsWith;
                }
                else if (methodName == "Contains")
                {
                    fct = WhereGroupFctEnum.ContainsStr;
                }
                else if (methodName == "EndsWith")
                {
                    fct = WhereGroupFctEnum.EndsWith;
                }
            }
            else if (array != null || (onType?.IsGenericType == true
                && onType.GetGenericTypeDefinition() == typeof(List<>)
                && IsListContainsElementType(onType.GetGenericArguments()[0])))
            {
                if (methodName == "Contains")
                {
                    fct = WhereGroupFctEnum.ListContains;
                    reverse = true;
                }
            }
            else if (onType != null && isListUsable(onType))
            {
                if (methodName == "Contains")
                {
                    fct = WhereGroupFctEnum.Equal;
                }
            }
            else if (node.Method.DeclaringType == typeof(Enumerable))
            {
                fct = WhereGroupFctEnum.Link;
            }

            else if (methodName == "GetElement" && node.Method.DeclaringType == typeof(LambdaExtractVariables))
            {

                ConstantExpression on = transformToConstant(node.Object);
                if (node.Arguments.Count == 1)
                {
                    ConstantExpression param = transformToConstant(node.Arguments[0]);
                    object? result = node.Method.Invoke(on.Value, new object?[] { param.Value });
                    if (parentExpression is BinaryExpression && param.Value != null && result != null)
                    {
                        SetQuickInfoToQueryBuilder(param.Value.ToString() ?? "", result);
                    }
                    return Expression.Constant(result, node.Method.ReturnType);
                }
            }

            if (fct == null && fctSql == null)
            {
                throw new Exception("Method " + methodName + " isn't allowed");
            }

            Array? capturedArray = null;
            if (array != null
                && (!databaseBuilder.ReplaceWhereByParameters || ScopeParameters != null)
                && TryEvaluateValue(array, out object? arrayValue)
                && arrayValue is Array valuesFromArray)
            {
                capturedArray = valuesFromArray;
                if (capturedArray.Cast<object?>().Any(value => value == null))
                {
                    Expression item = node.Arguments[1];
                    Expression isNull = Expression.Equal(item, Expression.Constant(null, item.Type));
                    object?[] nonNullValues = capturedArray.Cast<object?>().Where(value => value != null).ToArray();
                    if (nonNullValues.Length == 0)
                    {
                        Visit(isNull);
                    }
                    else
                    {
                        Array nonNullArray = Array.CreateInstance(item.Type, nonNullValues.Length);
                        for (int i = 0; i < nonNullValues.Length; i++)
                        {
                            nonNullArray.SetValue(nonNullValues[i], i);
                        }
                        Expression contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [item.Type],
                            Expression.Constant(nonNullArray), item);
                        Visit(Expression.OrElse(contains, isNull));
                    }
                    return node;
                }
            }

            WhereGroup newGroup = new();
            AddToParentGroup(newGroup);
            currentGroup = newGroup;
            if (nextGroupNegate)
            {
                currentGroup.negate = true;
                nextGroupNegate = false;
            }
            if (queryGroups.Count == 0)
            {
                queryGroupsBase.Add(newGroup);
            }
            queryGroups.Add(newGroup);

            if (capturedArray is { Length: 0 })
            {
                AddToParentGroup(new WhereGroupConstantOther("1 = 0"));
            }
            else if (fct != null)
            {
                fctMethodCall = (WhereGroupFctEnum)fct;
                if (reverse)
                {
                    IEnumerable<Expression> arguments = node.Arguments;
                    if (array != null)
                    {
                        arguments = [node.Arguments[1]];
                    }

                    TableMemberInfoSql? listMember = arguments
                        .Select(GetDirectQueryMember)
                        .FirstOrDefault(member => member?.HasQueryTransform == true);
                    foreach (Expression argument in arguments)
                    {
                        Visit(argument);
                    }
                    AddToParentGroup(new WhereGroupFct(fctMethodCall));
                    if (capturedArray != null)
                    {
                        AddCapturedArrayParameter(capturedArray, listMember);
                    }
                    else if (!databaseBuilder.ReplaceWhereByParameters
                        && listMember != null
                        && collectionExpression != null
                        && TryEvaluateValue(collectionExpression, out object? listValue)
                        && listValue is IList values)
                    {
                        List<object?> transformedValues = values
                            .Cast<object?>()
                            .Select(listMember.TransformQueryValue)
                            .ToList();
                        Visit(Expression.Constant(transformedValues));
                    }
                    else
                    {
                        Visit(collectionExpression);
                    }
                    if (databaseBuilder.ReplaceWhereByParameters
                        && capturedArray == null
                        && listMember != null
                        && currentGroup is WhereGroup listParameterGroup
                        && listParameterGroup.Groups.LastOrDefault()
                            is WhereGroupConstantParameter listParameter)
                    {
                        databaseBuilder.WhereParamsInfo[listParameter.Value]
                            .SetQueryTransform(listMember);
                    }
                }
                else
                {
                    Visit(node.Object);
                    AddToParentGroup(new WhereGroupFct(fctMethodCall));
                    foreach (Expression argument in node.Arguments)
                    {
                        Visit(argument);
                    }
                }
                fctMethodCall = WhereGroupFctEnum.None;
            }
            else if (fctSql != null)
            {
                AddToParentGroup(new WhereGroupFctSql((WhereGroupFctSqlEnum)fctSql));
                WhereGroup newGroup2 = new();
                AddToParentGroup(newGroup2);
                currentGroup = newGroup2;
                queryGroups.Add(newGroup2);
                Visit(node.Object ?? node.Arguments.FirstOrDefault());
                queryGroups.RemoveAt(queryGroups.Count - 1);
                currentGroup = queryGroups.LastOrDefault();
            }

            queryGroups.RemoveAt(queryGroups.Count - 1);
            currentGroup = queryGroups.LastOrDefault();
            return node;
        }

        private static bool IsListContainsElementType(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            return type == typeof(int) || type == typeof(long) || type == typeof(short)
                || type == typeof(decimal) || type == typeof(double) || type == typeof(float)
                || type == typeof(string) || type == typeof(Guid) || type == typeof(bool)
                || type == typeof(Date) || type == typeof(Datetime) || type == typeof(DateTime);
        }

        private void AddCapturedArrayParameter(Array values, TableMemberInfoSql? member)
        {
            string name;
            if (ScopeParameters != null)
            {
                name = GetParameterName(nameof(values), values);
            }
            else
            {
                int index = databaseBuilder.WhereParamsInfo.Count;
                do
                {
                    name = $"__array_{index++}_";
                }
                while (databaseBuilder.WhereParamsInfo.ContainsKey(name));
            }

            ParamsInfo parameter = new()
            {
                Name = name,
                DbType = GetCollectionElementDbType(values.GetType().GetElementType()!)!.Value,
                TypeLvl0 = values.GetType(),
                FctMethodCall = fctMethodCall,
            };
            if (member != null)
            {
                parameter.SetQueryTransform(member);
            }
            if (ScopeParameters == null)
            {
                parameter.SetValue(values);
            }

            databaseBuilder.WhereParamsInfo.Add(name, parameter);
            AddToParentGroup(new WhereGroupConstantParameter(name));
        }

        private static DbType? GetCollectionElementDbType(Type type)
        {
            if (type == typeof(Date)) return DbType.Date;
            if (type == typeof(Datetime)) return DbType.DateTime;
            return TableMemberInfoSql.GetDbType(type, null);
        }

        private ConstantExpression transformToConstant(Expression? expression)
        {
            if (expression is ConstantExpression constantExpression)
            {
                return constantExpression;
            }

            else if (expression is MemberExpression memberExpression)
            {
                ConstantExpression cst = transformToConstant(memberExpression.Expression);
                DataMemberInfo? member = DataMemberInfo.Create(memberExpression.Member);
                if (member != null && member.Type != null)
                {
                    object? on = member.GetValue(cst.Value);
                    return Expression.Constant(on, member.Type);
                }
            }
            throw new Exception("Can't transform to constant expression");
        }
        private string GetParameterName(string name, object? capturedValue)
        {
            if (ScopeParameters == null)
            {
                return name;
            }

            int index = ScopeParameters.Count;
            string scopeName;
            do
            {
                scopeName = $"__scope_{index++}_";
            }
            while (databaseBuilder.WhereParamsInfo.ContainsKey(scopeName));

            ScopeParameters.Add(scopeName, capturedValue!);
            return scopeName;
        }

        private void SetInfoToQueryBuilder(object? capturedValue)
        {
            List<DataMemberInfo> members = variableAccess;
            List<TableMemberInfoSql> result = new();

            foreach (DataMemberInfo member in members.ToList())
            {
                if (member.Type != null && member.Type.Name.StartsWith("<>"))
                {
                    members.Remove(member);
                }
            }
            if (members.Count == 0)
            {
                throw new Exception("No member found");
            }

            Type from = members[0].Type ?? throw new Exception("The first members for query " + string.Join(".", members.Select(m => m.Name) + " has no type"));
            string paramName = GetParameterName(string.Join(".", variableAccess.Select(v => v.Name)), capturedValue);

            if (databaseBuilder.WhereParamsInfo.ContainsKey(paramName))
            {
                // already present
                return;
            }

            Type? lastType = members.Last().Type;
            DbType? parameterType;
            if (lastType?.IsSZArray == true)
            {
                parameterType = GetCollectionElementDbType(lastType.GetElementType()!);
            }
            else if (lastType != null && lastType.GetInterfaces().Contains(typeof(IList)))
            {
                parameterType = TableMemberInfoSql.GetDbType(lastType.GetGenericArguments()[0], null);
            }
            else
            {
                parameterType = TableMemberInfoSql.GetDbType(lastType, null);
            }
            DbType dbType = parameterType ?? throw new Exception("Can't find a type to use inside sql for type " + from.Name);
            TableInfo? tableInfo = databaseBuilder.Storage.GetTableInfo(from);

            for (int i = 1; i < members.Count; i++)
            {
                if (tableInfo == null)
                {
                    throw new Exception("Can't find a table for the type " + from.Name);
                }
                TableMemberInfoSql memberInfo = tableInfo.Members.Find(m => m.Name == members[i].Name) ?? throw new Exception("Can't find a sql field for the field " + members[i].Name + " on the type " + from.Name);
                result.Add(memberInfo);
                if (memberInfo is ITableMemberInfoSqlLink memberInfoLink)
                {
                    tableInfo = memberInfoLink.TableLinked;
                }
                else
                {
                    tableInfo = null;
                }
            }

            databaseBuilder.WhereParamsInfo.Add(paramName, new ParamsInfo()
            {
                DbType = (DbType)dbType,
                MembersList = result,
                Name = paramName,
                TypeLvl0 = ScopeParameters == null ? from : capturedValue!.GetType(),
                Value = null,
                FctMethodCall = fctMethodCall,
            });

            AddToParentGroup(new WhereGroupConstantParameter(paramName));

        }

        private void SetQuickInfoToQueryBuilder(string paramName, object value)
        {
            paramName = GetParameterName(paramName, value);
            Type type = value.GetType();
            if (databaseBuilder.WhereParamsInfo.ContainsKey(paramName))
            {
                // already present
                return;
            }

            DbType dbType = TableMemberInfoSql.GetDbType(type, null) ?? throw new Exception("Can't find a type to use inside sql for type " + type.Name);

            databaseBuilder.WhereParamsInfo.Add(paramName, new ParamsInfo()
            {
                DbType = (DbType)dbType,
                MembersList = new List<TableMemberInfoSql>(),
                Name = paramName,
                TypeLvl0 = type,
                Value = null,
                FctMethodCall = fctMethodCall,
            });

            AddToParentGroup(new WhereGroupConstantParameter(paramName));

        }


        private bool isListUsable(Type type)
        {
            if (type.IsGenericType && type.GetInterfaces().Contains(typeof(IList)))
            {
                Type typeInList = type.GetGenericArguments()[0];
                Type? nullableOnType = Nullable.GetUnderlyingType(typeInList);
                if (nullableOnType != null)
                {
                    typeInList = nullableOnType;
                }
                if (typeInList != null && typeInList.GetInterfaces().Contains(typeof(IStorable)))
                {
                    return true;
                }
            }
            return false;
        }
    }


    public class LambdaToPath : ExpressionVisitor
    {
        private readonly List<string> Paths = new();

        private static LambdaToPath? instance;
        private static readonly SemaphoreSlim mutex = new(1, 1);


        public static string Translate(Expression expression)
        {
            mutex.Wait();
            instance ??= new LambdaToPath();
            instance.Paths.Clear();
            instance.Visit(expression);
            string result = string.Join(".", instance.Paths);
            mutex.Release();
            return result;
        }

        protected override Expression VisitMember(MemberExpression m)
        {
            Paths.Insert(0, m.Member.Name);
            return base.VisitMember(m);
        }
    }

    public class LambdaExtractVariables : ExpressionVisitor
    {
        private List<Type> types = new();

        private Dictionary<string, object?> parameters;
        private bool isOnParam = false;
        private int changedLvl = 0;
        private DataMemberInfo? memberInfo;
        private MethodInfo GetElementFct;

        public LambdaExtractVariables(Dictionary<string, object?> parameters)
        {
            this.parameters = parameters;
            GetElementFct = this.GetType().GetMethod("GetElement") ?? throw new Exception("Impossible");
        }
        public Expression Extract(Expression exp)
        {
            return Visit(exp);
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (memberInfo != null && !isOnParam)
            {
                changedLvl = 1;
                if (!parameters.ContainsKey(memberInfo.Name))
                {
                    object? o = memberInfo.GetValue(node.Value);
                    if (o != null)
                    {
                        object? newObjTemp = Activator.CreateInstance(o.GetType());
                        parameters.Add(memberInfo.Name, newObjTemp);
                    }
                    else
                    {
                        throw new Exception("You must set a value inside the field" + memberInfo.Name);
                    }
                }
                ConstantExpression constant = Expression.Constant(this, typeof(LambdaExtractVariables));
                return constant;
            }
            return base.VisitConstant(node);
        }
        protected override Expression VisitParameter(ParameterExpression node)
        {
            isOnParam = true;
            return base.VisitParameter(node);
        }
        public X GetElement<X>(string name)
        {
            if (this.parameters.ContainsKey(name) && parameters[name] is X casted)
            {
                return casted;
            }
            throw new Exception("Can't find variable " + name);
        }

        protected override Expression VisitMember(MemberExpression m)
        {
            bool isBase = types.Count == 0;
            if (isBase)
            {
                isOnParam = false;
                changedLvl = 0;
            }
            types.Insert(0, m.Type);

            if (m.Expression != null)
            {
                DataMemberInfo? localMember = DataMemberInfo.Create(m.Member);
                memberInfo = localMember;
                Expression result = Visit(m.Expression);
                if (localMember != null)
                {
                    if (changedLvl == 1 && localMember.Type != null)
                    {
                        // remove first level to remove local variable call
                        MethodInfo method = GetElementFct.MakeGenericMethod(localMember.Type);
                        result = Expression.Call(result, method, Expression.Constant(localMember.Name));
                        changedLvl++;
                        return result;
                    }
                    else if (changedLvl == 2)
                    {
                        m = Expression.Property(result, localMember.Name);
                    }
                }
                memberInfo = null;
            }
            if (isBase)
            {
                types.Clear();
            }
            return m;

        }

    }

    internal class ParameterReplacer : ExpressionVisitor
    {
        private readonly ParameterExpression _parameter;
        private readonly Expression _replacement;

        public ParameterReplacer(ParameterExpression parameter, Expression replacement)
        {
            _parameter = parameter;
            _replacement = replacement;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            return node == _parameter ? _replacement : node;
        }
    }
}

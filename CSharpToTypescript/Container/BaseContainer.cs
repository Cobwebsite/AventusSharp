using AventusSharp.Data;
using AventusSharp.Data.CustomTableMembers;
using AventusSharp.Routes;
using AventusSharp.Routes.Request;
using AventusSharp.Tools;
using AventusSharp.Tools.Attributes;
using AventusSharp.WebSocket;
using AventusSharp.WebSocket.Event;
using Microsoft.Build.Framework;
using Microsoft.CodeAnalysis;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using static System.Net.Mime.MediaTypeNames;

namespace CSharpToTypescript.Container
{
    public enum IsContainerResult
    {
        TrueAndExport,
        True,
        False
    }
    public abstract class BaseContainer
    {
        public static bool enumToTypeof = false;
        public List<ISymbol> unresolved = new List<ISymbol>();
        public Dictionary<string, List<string>> importedFiles = new Dictionary<string, List<string>>();
        public string Namespace { get; protected set; } = "";
        public INamedTypeSymbol type;
        public string Content { get; private set; } = "";

        public bool CanBeAdded { get; protected set; } = true;

        public bool IsConvertible { get; set; } = false;

        protected Dictionary<string, string?> defaultValueForGenerics = new Dictionary<string, string?>();

        public Type realType;

        public bool IsInternal { get; set; } = false;


        public BaseContainer(INamedTypeSymbol type)
        {
            this.type = type;

            var splitted = type.ContainingSymbol.ToString()?.Split(".").ToList();
            if (splitted != null)
            {
                splitted.RemoveAt(0);
                Namespace = string.Join(".", splitted);
            }
            string sep = ".";
            if (type.ContainingSymbol.ToString() != type.ContainingNamespace.ToString())
            {
                sep = "+";
            }
            string fullName = type.ContainingSymbol.ToString() + sep + type.Name;
            if (type.IsGenericType)
            {
                fullName += "`" + type.TypeParameters.Length;
            }
            Type? realType = Tools.GetTypeFromFullName(fullName);
            if (realType == null)
            {
                throw new Exception("something went wrong");
            }
            this.realType = realType;

            object? attr = this.realType.GetCustomAttributes(false).ToList().Find(p => p is Export);
            if (attr != null)
            {
                Export typescriptAttr = (Export)attr;
                if (typescriptAttr.Namespace != null)
                {
                    Namespace = typescriptAttr.Namespace;
                }
                if (typescriptAttr.Internal != null)
                {
                    IsInternal = (bool)typescriptAttr.Internal;
                }
            }
        }
        public void Write()
        {
            Content = WriteAction();
        }
        protected abstract string WriteAction();

        protected FileWriter fileWriter = new FileWriter();
        public string GetIndentedText(string txt)
        {
            return fileWriter.GetIndentedText(txt);
        }
        public void AddTxt(string txt, List<string> result)
        {
            fileWriter.AddTxt(txt, result);
        }
        public void AddTxt(List<string> txts, List<string> result)
        {
            fileWriter.AddTxt(txts, result);
        }
        public void AddTxtOpen(string txt, List<string> result)
        {
            fileWriter.AddTxtOpen(txt, result);
        }
        public void AddTxtClose(string txt, List<string> result)
        {
            fileWriter.AddTxtClose(txt, result);
        }

        public void AddIndent()
        {
            fileWriter.AddIndent();
        }
        public void RemoveIndent()
        {
            fileWriter.RemoveIndent();
        }

        public static string GetAccessibilityExport(ISymbol type)
        {
            return type.DeclaredAccessibility switch
            {
                Accessibility.Public => "export ",
                Accessibility.Protected => "export ",
                Accessibility.Friend => "export ",
                Accessibility.ProtectedAndFriend => "export ",
                Accessibility.ProtectedOrFriend => "export ",
                _ => ""
            };
        }
        public static string GetAccessibility(ISymbol type)
        {
            string result = type.DeclaredAccessibility switch
            {
                Accessibility.Public => "public ",
                Accessibility.Protected => "protected ",
                Accessibility.Private => "private ",
                Accessibility.Friend => "protected ",
                Accessibility.ProtectedAndFriend => "protected ",
                Accessibility.ProtectedOrFriend => "protected ",
                _ => ""
            };
            if (type.IsStatic)
            {
                result += "static ";
            }

            if (type is IFieldSymbol field)
            {
                if (field.IsReadOnly || field.IsConst)
                {
                    result += "readonly ";
                }
            }

            if (type.IsOverride)
            {
                result += "override ";
            }
            return result;
        }
        public static string GetAccessibility(MethodInfo info)
        {
            string access = info.IsPublic ? "public " :
                    info.IsPrivate ? "private " :
                    info.IsFamily ? "protected " :
                    info.IsAssembly ? "internal " :
                    info.IsFamilyOrAssembly ? "protected internal " :
                    info.IsFamilyAndAssembly ? "private protected " : "";

            return $"{access}{(info.IsStatic ? "static " : "")}";
        }
        protected string GetDocumentation(ISymbol type)
        {
            List<string> result = new List<string>();
            string commentTxt = type.GetDocumentationCommentXml() ?? "";
            Match match = Regex.Match(commentTxt, @"<summary>([\s|\S]*)</summary>");
            if (match.Success)
            {
                string[] comments = match.Groups[1].Value.Trim().Split("\n");
                AddTxt("/**", result);
                foreach (string comment in comments)
                {
                    AddTxt(" * " + comment.Trim(), result);
                }

                AddTxt(" */", result);
            }
            return string.Join("\n", result);
        }

        protected IMethodSymbol? GetMethod(MethodInfo method)
        {
            return GetMethod(method.Name);
        }
        protected IMethodSymbol? GetMethod(string name)
        {
            foreach (ISymbol symbol in type.GetMembers())
            {

                if (symbol is IMethodSymbol methodSymbol && methodSymbol.MethodKind != MethodKind.Constructor && methodSymbol.Name == name)
                {
                    return methodSymbol;
                }
            }
            return null;
        }
        public virtual string GetTypeName(Type type, int depth = 0, bool genericExtendsConstraint = false)
        {
            if (type.IsGenericTypeParameter)
            {
                return type.Name;
            }
            return GetTypeName(Tools.GetTypeSymbol(type), depth, genericExtendsConstraint);
        }

        public string GetAventusTypeName(string type)
        {
            string result = applyReplacer(ProjectManager.Config.replacer.all, "", type) ?? "";
            return CustomReplacer(null, "", result) ?? "";
        }
        public virtual string GetTypeName(ISymbol type, int depth = 0, bool genericExtendsConstraint = false)
        {
            if (type is IArrayTypeSymbol array)
            {
                string element = GetTypeName(array.ElementType, depth + 1, genericExtendsConstraint);
                if (element.EndsWith("?"))
                {
                    element = "(" + element.TrimEnd('?') + " | null)";
                }
                element += string.Concat(Enumerable.Repeat("[]", array.Rank));
                element += array.NullableAnnotation == NullableAnnotation.Annotated ? "?" : "";
                return element;
            }

            bool isNullable = false;
            if (type is ITypeSymbol typeSymbol && typeSymbol.NullableAnnotation == NullableAnnotation.Annotated)
            {
                isNullable = true;
                if (typeSymbol is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
                {
                    type = named.TypeArguments[0];
                }
            }

            string name;
            if (ProjectManager.IsInternalAssembly(type.ContainingAssembly))
            {
                SyntaxTree? general = this.type.Locations[0].SourceTree;
                SyntaxTree? current = type.Locations[0].SourceTree;
                if (general != current)
                {
                    // need to load file
                    if (!unresolved.Contains(type) && type.GetFullName() != typeof(IStorable).FullName
                        && type.GetFullName() != typeof(IStorableEntity).FullName
                        && type.GetFullName() != typeof(IStorableGuid).FullName
                        && type.GetFullName() != typeof(IStorableString).FullName)
                    {
                        unresolved.Add(type);
                    }
                }

                name = type.Name;
            }
            else
            {
                name = type.ToString() ?? "";
            }

            bool isFull = false;
            if (type is INamedTypeSymbol namedTypeSymbol)
                name = GetVariantTypeName(namedTypeSymbol, depth, genericExtendsConstraint, name, out isFull);
            if (enumToTypeof && type is ITypeSymbol typeSymbol1 && typeSymbol1.TypeKind == TypeKind.Enum)
            {
                name = "typeof " + name;
            }
            if (!isFull && type is INamedTypeSymbol namedType && namedType.IsGenericType && namedType.Name != "Nullable")
            {
                name = name.Split("<")[0];
                name = DetermineGenericType(namedType, name, depth, genericExtendsConstraint);
            }
            //name = Replacer(name);
            if (isNullable && !name.EndsWith("?"))
            {
                name += "?";
            }
            return name;
        }
        protected string DetermineGenericType(INamedTypeSymbol type, string? name, int depth, bool genericExtendsConstraint)
        {
            // if empty name => mabye its a full replacement by the user
            if (name == "")
            {
                return name;
            }
            // it's an internal case for list and dico
            if (name == null)
            {
                name = "";
            }
            int i = 0;
            if (type.AllInterfaces.ToList().Find(p => Tools.IsSameType<IStorableEntity>(p)) != null)
            {
                i = 1;
            }
            List<string> gens = new List<string>();
            for (; i < type.TypeArguments.Length; i++)
            {
                ITypeSymbol genericType = type.TypeArguments[i];
                gens.Add(ParseGenericType(genericType, depth, genericExtendsConstraint));
            }
            if (gens.Count > 0)
            {
                name += "<" + string.Join(", ", gens) + ">";
            }
            return name;
        }

        protected virtual string ParseGenericType(ITypeSymbol type, int depth, bool genericExtendsConstraint)
        {
            if (type is INamedTypeSymbol casted)
            {
                return GetTypeName(casted, depth + 1);
            }
            if (type is ITypeParameterSymbol typeParameter)
            {
                if (genericExtendsConstraint)
                {
                    List<string> extends = new List<string>();
                    foreach (ITypeSymbol genericConstraint in typeParameter.ConstraintTypes)
                    {
                        string extendsTemp = GetTypeName(genericConstraint, depth + 1);
                        if (extendsTemp != "")
                        {
                            extends.Add(extendsTemp);
                        }
                    }
                    string result = type.Name;
                    if (extends.Count > 0)
                    {
                        result += " extends " + string.Join(", ", extends);
                    }
                    if (defaultValueForGenerics.ContainsKey(type.Name) && !string.IsNullOrEmpty(defaultValueForGenerics[type.Name]))
                    {
                        result += " = " + defaultValueForGenerics[type.Name];
                    }
                    return result;
                }
            }

            return type.Name;
        }


        protected bool HasAttribute<X>(ISymbol type)
        {
            return type.GetAttributes().ToList()
                .Find(p => p.AttributeClass != null && p.AttributeClass.ToString() == typeof(X).FullName) != null;
        }


        public string GetVariantTypeName(INamedTypeSymbol type, int depth, bool genericExtendsConstraint, string name, out bool isFull)
        {
            isFull = false;
            string fullName = type.GetFullName();
            Type? compiledType = Tools.GetCompiledType(type);
            if (compiledType == null)
            {
                throw new Exception("Impossible : can't convert type " + type);
            }

            bool isNullable = false;
            if (fullName == "System.Nullable" && type is INamedTypeSymbol namedTypeSymbol)
            {
                fullName = namedTypeSymbol.TypeArguments[0].GetFullName();
                isNullable = true;
            }
            string result = name;
            if (fullName == typeof(int).FullName) result = "number";
            else if (fullName == typeof(double).FullName) result = "number";
            else if (fullName == typeof(long).FullName) result = "number";
            else if (fullName == typeof(float).FullName) result = "number";
            else if (fullName == typeof(decimal).FullName) result = "number";
            else if (fullName == typeof(bool).FullName) result = "boolean";
            else if (fullName == typeof(string).FullName || fullName == typeof(Guid).FullName) result = "string";
            else if (fullName == typeof(Enum).FullName) result = "Aventus.Enum";
            else if (fullName == typeof(TimeOnly).FullName) result = "Aventus.Time";
            else if (fullName == typeof(Date).FullName) result = "Aventus.Date";
            else if (fullName == typeof(Datetime).FullName || fullName == typeof(DateTime).FullName) result = "Aventus.DateTime";
            else if (fullName == typeof(IStorable).FullName || fullName == typeof(IStorableEntity).FullName
                || fullName == typeof(IStorableGuid).FullName || fullName == typeof(IStorableString).FullName) result = "Aventus.IData";
            else if (fullName == typeof(StorableComposite<,,>).FullName?.Split('`')[0])
            {
                isFull = true;
                result = GetAventusTypeName("AventusSharp.Data.StorableBase");
            }
            else if (fullName == typeof(GenericError).FullName) result = "Aventus.GenericError";
            else if (fullName == typeof(Router).FullName) result = "Aventus.HttpRoute";
            else if (fullName == typeof(WsEvent<>).FullName?.Split("`")[0]) result = "AventusSharp.WebSocket.WsEvent";
            else if (fullName == typeof(WsRouter).FullName) result = "AventusSharp.WebSocket.Router";
            else if (fullName == typeof(WsEndPoint).FullName) result = "AventusSharp.WebSocket.EndPoint";
            else if (fullName == typeof(AventusSharp.SSE.SSEEndPoint).FullName) result = "AventusSharp.SSE.EndPoint";
            else if (fullName == typeof(AventusSharp.SSE.Event.SSEEvent<>).FullName?.Split("`")[0]) result = "AventusSharp.SSE.SSEEvent";
            else if (fullName == typeof(HttpFile).FullName) result = "File";
            else if (fullName == typeof(StorableListInt).FullName) result = "number[]";
            else if (fullName == typeof(StorableListFloat).FullName) result = "number[]";
            else if (fullName == typeof(StorableListDouble).FullName) result = "number[]";
            else if (fullName == typeof(StorableListBool).FullName) result = "boolean[]";
            else if (fullName == typeof(StorableListString).FullName) result = "string[]";
            else if (compiledType.GetInterfaces().Contains(typeof(IDictionary)))
            {
                isFull = true;
                result = DetermineGenericType(type, null, depth, genericExtendsConstraint);
                result = "Map" + result;
            }
            else if (compiledType.GetInterfaces().Contains(typeof(IList)))
            {
                isFull = true;
                result = DetermineGenericType(type, null, depth, genericExtendsConstraint);

                if (result.StartsWith("<"))
                {
                    result = result.Substring(1, result.Length - 2);
                }
                result += "[]";
            }

            if (isNullable)
            {
                fullName += "?";
            }
            result = applyReplacer(ProjectManager.Config.replacer.all, fullName, result) ?? "";
            return CustomReplacer(type, fullName, result) ?? "";
        }
        protected virtual string? CustomReplacer(ISymbol? type, string fullname, string? result)
        {
            return result;
        }

        public void addImport(string file, string toImport)
        {
            file = ProjectManager.Config.AbsoluteUrl(file);
            if (!importedFiles.ContainsKey(file))
            {
                importedFiles[file] = new();
            }
            if (!importedFiles[file].Contains(toImport))
            {
                importedFiles[file].Add(toImport);
            }
        }
        protected string? applyReplacer(ProjectConfigReplacerPart part, string fullname, string? result)
        {
            foreach (KeyValuePair<string, ProjectConfigReplacerInfo> info in part.type)
            {
                if (fullname != "" && info.Key == fullname)
                {
                    result = info.Value.result;
                    if (!string.IsNullOrEmpty(info.Value.file))
                    {
                        string file = ProjectManager.Config.AbsoluteUrl(info.Value.file);
                        if (!importedFiles.ContainsKey(file))
                        {
                            importedFiles[file] = new();
                        }
                        if (!importedFiles[file].Contains(result))
                        {
                            if (info.Value.useTypeImport)
                            {
                                importedFiles[file].Add("type " + result);
                            }
                            else
                            {
                                importedFiles[file].Add(result);
                            }
                        }
                    }
                    break;
                }
            }

            foreach (KeyValuePair<string, ProjectConfigReplacerInfo> info in part.result)
            {
                if (info.Key == result)
                {
                    result = info.Value.result;
                    if (!string.IsNullOrEmpty(info.Value.file))
                    {
                        string file = ProjectManager.Config.AbsoluteUrl(info.Value.file);
                        if (!importedFiles.ContainsKey(file))
                        {
                            importedFiles[file] = new();
                        }
                        if (!importedFiles[file].Contains(result))
                        {
                            if (info.Value.useTypeImport)
                            {
                                importedFiles[file].Add("type " + result);
                            }
                            else
                            {
                                importedFiles[file].Add(result);
                            }
                        }
                    }
                    break;
                }
            }

            return result;
        }
    }
}

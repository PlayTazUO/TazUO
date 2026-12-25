// Shamelessly copied from https://stackoverflow.com/a/43498938
// Modified slightly.

using System;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using ClassicUO.Configuration;

namespace ClassicUO.Common;

public class Accessor<T>
{
    private readonly Action<T> _setter;
    private readonly Func<T> _getter;

    /// <summary>
    /// The shared settings scope the bound property lives in, when the getter could be inspected.
    /// <see langword="null"/> for per-character properties and custom bindings.
    /// </summary>
    public SettingsScope? Scope { get; }

    /// <summary>
    /// The CLR member the expression accessor is bound to, when it could be inspected.
    /// <see langword="null"/> for callback accessors and explicit scope bindings.
    /// </summary>
    public MemberInfo Member { get; }

    public Accessor(Func<T> getter, Action<T> setter, SettingsScope? scope = null)
    {
        _getter = getter;
        _setter = setter;
        Scope = scope;
    }

    /// <summary>
    /// Represents a strongly typed property or field accessor.
    /// Note that this constructor <b>will throw at runtime</b> if any of the following is true:
    /// <li>The given expression is invalid</li>
    /// <li>The given expression is missing a getter or a setter</li>
    /// <li>The given expression is for a different type than the underlying field</li>
    ///
    /// <example>
    /// <code>new Accessor&lt;int&gt;(() => profile.MaxJournalEntries)</code>
    /// </example>
    /// </summary>
    /// <param name="expr">The property expression e.g., <code>() => profile.MaxJournalEntries</code></param>
    /// <param name="exprName">The expression parameter name. Supplied by the compiler.</param>
    /// <exception cref="ArgumentNullException">Thrown if the expression itself is null</exception>
    /// <exception cref="ArgumentException">
    /// Thrown if the expression is invalid; An expression must be a <see cref="MemberExpression"/> and its type must be correct.
    /// <p>
    /// For example, passing a <see langword="float"/> accessor for a <see langword="bool"/> property will result in this exception.
    /// </p>
    /// </exception>
    /// <exception cref="InvalidOperationException">Thrown if the expression is mossing a getter or setter method implementation (e.g., get/set-only properties)</exception>
    public Accessor(Expression<Func<T>> expr, [CallerArgumentExpression(nameof(expr))] string exprName = null)
    {
        ArgumentNullException.ThrowIfNull(expr);

        if (expr.Body is not MemberExpression memberExpression)
            throw new ArgumentException($"Expression '{exprName}' is not a member expression.");

        Expression instanceExpression = memberExpression.Expression;
        ParameterExpression parameter = Expression.Parameter(typeof(T));
        Member = memberExpression.Member;
        Scope = DetectScope(memberExpression);

        switch (memberExpression.Member)
        {
            case PropertyInfo propertyInfo:
                MethodInfo setMethod = propertyInfo.GetSetMethod() ?? throw new InvalidOperationException($"Property '{propertyInfo.Name}' does not have a setter.");
                MethodInfo getMethod = propertyInfo.GetGetMethod() ?? throw new InvalidOperationException($"Property '{propertyInfo.Name}' does not have a setter.");

                _setter = Expression.Lambda<Action<T>>(Expression.Call(instanceExpression, setMethod, parameter), parameter).Compile();
                _getter = Expression.Lambda<Func<T>>(Expression.Call(instanceExpression, getMethod)).Compile();
                break;
            case FieldInfo fieldInfo:
                _setter = Expression.Lambda<Action<T>>(Expression.Assign(memberExpression, parameter), parameter).Compile();
                _getter = Expression.Lambda<Func<T>>(Expression.Field(instanceExpression,fieldInfo)).Compile();
                break;
        }

    }

    public void Set(T value) => _setter(value);

    public T Get() => _getter();

    /// <summary>
    /// Walks a member expression's instance chain looking for one of the shared settings roots
    /// (<see cref="ProfileManager.GlobalSettings"/>, <see cref="ProfileManager.ServerSettings"/>,
    /// <see cref="ProfileManager.AccountSettings"/>, or <see cref="Settings.GlobalSettings"/>).
    /// </summary>
    private static SettingsScope? DetectScope(MemberExpression memberExpression)
    {
        for (Expression current = memberExpression; current != null;)
        {
            if (current is not MemberExpression member)
                break;

            if (member.Member.Name == "GlobalSettings"
                && (member.Member.DeclaringType == typeof(ProfileManager) || member.Member.DeclaringType == typeof(Settings)))
                return SettingsScope.Global;

            if (member.Member.DeclaringType == typeof(ProfileManager))
            {
                if (member.Member.Name == "ServerSettings")
                    return SettingsScope.Server;

                if (member.Member.Name == "AccountSettings")
                    return SettingsScope.Account;
            }

            current = member.Expression;
        }

        return null;
    }
}

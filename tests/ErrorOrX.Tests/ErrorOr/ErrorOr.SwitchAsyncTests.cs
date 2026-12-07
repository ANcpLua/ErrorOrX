namespace ErrorOrX.Tests.ErrorOr;

public class SwitchAsyncTests
{
    [Fact]
    public async Task CallingSwitchAsync_WhenIsSuccess_ShouldExecuteThenAction()
    {
        // Arrange
        ErrorOr<Person> errorOrPerson = new Person();

        // Act
        var action = () => errorOrPerson.SwitchAsync(
            ThenAction,
            ElsesAction);

        // Assert
        await action.Should().NotThrowAsync();
        return;

        Task ThenAction(Person person)
        {
            return Task.FromResult(person.Should().BeEquivalentTo(errorOrPerson.SuccessValue));
        }

        static Task ElsesAction(IReadOnlyList<Error> _)
        {
            throw new UnreachableException();
        }
    }

    [Fact]
    public async Task CallingSwitchAsync_WhenIsError_ShouldExecuteElseAction()
    {
        // Arrange
        ErrorOr<Person> errorOrPerson = (Error[])[Error.Validation(), Error.Conflict()];

        // Act
        var action = () => errorOrPerson.SwitchAsync(
            ThenAction,
            ElsesAction);

        // Assert
        await action.Should().NotThrowAsync();
        return;

        static Task ThenAction(Person _)
        {
            throw new UnreachableException();
        }

        Task ElsesAction(IReadOnlyList<Error> errors)
        {
            return Task.FromResult(errors.Should().BeEquivalentTo(errorOrPerson.Errors));
        }
    }

    [Fact]
    public async Task CallingSwitchFirstAsync_WhenIsSuccess_ShouldExecuteThenAction()
    {
        // Arrange
        ErrorOr<Person> errorOrPerson = new Person();

        // Act
        var action = () => errorOrPerson.SwitchFirstAsync(
            ThenAction,
            OnFirstErrorAction);

        // Assert
        await action.Should().NotThrowAsync();
        return;

        Task ThenAction(Person person)
        {
            return Task.FromResult(person.Should().BeEquivalentTo(errorOrPerson.SuccessValue));
        }

        static Task OnFirstErrorAction(Error _)
        {
            throw new UnreachableException();
        }
    }

    [Fact]
    public async Task CallingSwitchFirstAsync_WhenIsError_ShouldExecuteOnFirstErrorAction()
    {
        // Arrange
        ErrorOr<Person> errorOrPerson = (Error[])[Error.Validation(), Error.Conflict()];

        // Act
        var action = () => errorOrPerson.SwitchFirstAsync(
            ThenAction,
            OnFirstErrorAction);

        // Assert
        await action.Should().NotThrowAsync();
        return;

        static Task ThenAction(Person _)
        {
            throw new UnreachableException();
        }

        Task OnFirstErrorAction(Error errors)
        {
            return Task.FromResult(errors.Should().BeEquivalentTo(errorOrPerson.Errors[0])
                .And.BeEquivalentTo(errorOrPerson.FirstError));
        }
    }

    [Fact]
    public async Task CallingSwitchFirstAsyncAfterThenAsync_WhenIsSuccess_ShouldExecuteThenAction()
    {
        // Arrange
        ErrorOr<Person> errorOrPerson = new Person();

        // Act
        var action = () => errorOrPerson
            .ThenAsync(static person => Task.FromResult(person))
            .SwitchFirstAsync(
                ThenAction,
                OnFirstErrorAction);

        // Assert
        await action.Should().NotThrowAsync();
        return;

        Task ThenAction(Person person)
        {
            return Task.FromResult(person.Should().BeEquivalentTo(errorOrPerson.SuccessValue));
        }

        static Task OnFirstErrorAction(Error _)
        {
            throw new UnreachableException();
        }
    }

    [Fact]
    public async Task CallingSwitchAsyncAfterThenAsync_WhenIsSuccess_ShouldExecuteThenAction()
    {
        // Arrange
        ErrorOr<Person> errorOrPerson = new Person();

        // Act
        var action = () => errorOrPerson
            .ThenAsync(static person => Task.FromResult(person))
            .SwitchAsync(ThenAction, ElsesAction);

        // Assert
        await action.Should().NotThrowAsync();
        return;

        Task ThenAction(Person person)
        {
            return Task.FromResult(person.Should().BeEquivalentTo(errorOrPerson.SuccessValue));
        }

        static Task ElsesAction(IReadOnlyList<Error> _)
        {
            throw new UnreachableException();
        }
    }

    private sealed record Person;
}

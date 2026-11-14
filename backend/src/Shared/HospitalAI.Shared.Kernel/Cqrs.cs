namespace HospitalAI.Shared.Kernel;

// Writes: go through domain entities with change tracking. See ADR-0002.
#pragma warning disable CA1040 // Marker interfaces bind each request to its handler at compile time
public interface ICommand;
public interface ICommand<TResult>;

// Reads: untracked projections straight into DTOs; never write.
public interface IQuery<TResult>;
#pragma warning restore CA1040

public interface ICommandHandler<in TCommand>
    where TCommand : ICommand
{
    Task<Result> Handle(TCommand command, CancellationToken cancellationToken);
}

public interface ICommandHandler<in TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    Task<Result<TResult>> Handle(TCommand command, CancellationToken cancellationToken);
}

public interface IQueryHandler<in TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    Task<Result<TResult>> Handle(TQuery query, CancellationToken cancellationToken);
}

using System.Text;
using Confluent.Kafka;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.Extensions.Options;
using Radar.Contracts;

namespace Radar.Execution.Messaging;

/// <summary>Publishes what a search ended with, for the API to store.</summary>
public interface ISearchResultPublisher
{
    Task PublishAsync(SearchOutcome outcome, CancellationToken cancellationToken);
}

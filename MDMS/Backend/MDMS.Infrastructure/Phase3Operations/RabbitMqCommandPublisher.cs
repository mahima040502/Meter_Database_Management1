using System.Text;
using System.Text.Json;
using MDMS.Application.Phase3Contracts;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace MDMS.Infrastructure.Phase3Operations;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string ExchangeName { get; set; } = "mdms.commands.exchange";
    public string QueueName { get; set; } = "mdms.commands.queue";
    public string RoutingKey { get; set; } = "meter.command";
}

public sealed class RabbitMqCommandPublisher(IOptions<RabbitMqOptions> options) : IRabbitMqCommandPublisher
{
    private readonly RabbitMqOptions _options = options.Value;

    public async Task PublishAsync(MeterCommandMessage message, CancellationToken ct = default)
    {
        var factory = new ConnectionFactory
        {
            HostName = _options.HostName,
            Port = _options.Port,
            UserName = _options.UserName,
            Password = _options.Password
        };

        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        await channel.ExchangeDeclareAsync(_options.ExchangeName, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(_options.QueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(_options.QueueName, _options.ExchangeName, _options.RoutingKey, cancellationToken: ct);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
        var props = new BasicProperties { Persistent = true };

        await channel.BasicPublishAsync(
            exchange: _options.ExchangeName,
            routingKey: _options.RoutingKey,
            mandatory: false,
            basicProperties: props,
            body: body,
            cancellationToken: ct);
    }
}

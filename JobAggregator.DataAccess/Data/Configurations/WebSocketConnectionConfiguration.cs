using JobAggregator.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobAggregator.DataAccess.Data.Configurations;

internal sealed class WebSocketConnectionConfiguration : IEntityTypeConfiguration<WebSocketConnection>
{
    public void Configure(EntityTypeBuilder<WebSocketConnection> builder)
    {
        builder
            .HasKey(w => w.ConnectionId);
    }
}

namespace JobAggregator.DataAccess.Entities
{
    public class JobLocation
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid JobPostId { get; set; }
        public string? Province { get; set; }
        public string? District { get; set; }
        
        public string? ExactAddress { get; set; }
        
        public virtual JobPost? JobPost { get; set; }
    }
}

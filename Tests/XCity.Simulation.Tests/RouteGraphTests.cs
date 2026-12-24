using System.Collections.Generic;
using System.Reflection;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class RouteGraphTests
    {
        [Fact]
        public void WideFrontierKeepsEqualCostOrderAndResetsAfterEarlyExit()
        {
            const RoadLaneAgents agent = RoadLaneAgents.Car;
            var graph = new RouteGraph();
            int start = graph.Add(default);
            int goal = graph.Add(default);
            for (int i = 0; i < 150; i++)
            {
                int via = graph.Add(default);
                graph.Link(start, via, i, 1, agent);
                graph.Link(via, goal, 150 + i, 1, agent);
            }
            var tags = new List<int>();
            Assert.True(graph.Find(start, 2, agent, 1, tags));
            Assert.False(graph.Find(goal, start, agent, 1, tags));
            Assert.True(graph.Find(start, goal, agent, 1, tags));
            Assert.Equal(new[] { 0, 150 }, tags);
        }

        [Fact]
        public void RepeatedSearchesIsolateCostsAcrossEarlyExitsGrowthAndGenerationWrap()
        {
            const RoadLaneAgents agent = RoadLaneAgents.Car;
            var graph = new RouteGraph();
            int start = graph.Add(default);
            int goal = graph.Add(default);
            int detour = graph.Add(default);
            graph.Link(start, goal, 10, 1, agent);
            graph.Link(start, detour, 20, 2, agent);
            graph.Link(detour, goal, 30, 3, agent);
            graph.Link(detour, start, 40, 4, agent);
            var tags = new List<int>();

            Assert.True(graph.Find(start, goal, agent, 1, tags));
            Assert.Equal(new[] { 10 }, tags);
            Assert.False(graph.Find(-1, goal, agent, 1, tags));
            Assert.Empty(tags);

            // The first search wrote generation 1 at a lower cost to the same goal.
            typeof(RouteGraph).GetField("_generation", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(graph, uint.MaxValue);
            Assert.True(graph.Find(detour, goal, agent, 1, tags));
            Assert.Equal(new[] { 30 }, tags);
            Assert.False(graph.Find(goal, start, agent, 1, tags));
            Assert.Empty(tags);
            Assert.True(graph.Find(start, start, agent, 1, tags));
            Assert.Empty(tags);
            Assert.True(graph.Find(start, start, agent, 1, tags, loop: true, laneCount: 2));
            Assert.Equal(new[] { 20, 40 }, tags);

            int added = graph.Add(default); // Reuse the old virtual seed index as a real vertex.
            graph.Link(goal, added, 50, 2, agent);
            Assert.True(graph.Find(goal, added, agent, 1, tags));
            Assert.Equal(new[] { 50 }, tags);
            Assert.True(graph.Find(start, start, agent, 1, tags, loop: true, laneCount: 2));
            Assert.Equal(new[] { 20, 40 }, tags);
        }
    }
}

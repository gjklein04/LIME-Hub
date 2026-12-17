  // The chat model enhances the original message once in DSH's pre-step.
  // Queue entries and immediate sends use the same per-chat selections.
  function messageOptions(choice,draft,explicitComfy=false){
    const enhance=!!draft && choice.tools.includes('enhance');
    const comfy=explicitComfy || choice.tools.includes('comfy');
    const context=[
      comfy?(draft?COMFY_DIRECT_PREFIX:COMFY_KICKOFF_PROMPT):'',
      enhance?guidance(draft,guideSettings(choice.owner),'enhance'):'',
      selectedKnowledge(choice)
    ].filter(Boolean).join('\n\n');
    return {context,enhance,topic:searchTopic(choice,draft)};
  }

local s,id=GetID()
function s.initial_effect(c)
 local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY);e:SetType(EFFECT_TYPE_ACTIVATE);e:SetCode(EVENT_CHAINING);e:SetCondition(s.condition);e:SetCost(s.cost);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.condition(e,tp,eg,ep,ev,re,r,rp) return rp~=tp and Duel.IsChainNegatable(ev) end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk) if chk==0 then return Duel.CheckLPCost(tp,1000) end Duel.PayLPCost(tp,1000) end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk) if chk==0 then return true end Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0);if re:GetHandler():IsDestructable() then Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0) end end
function s.operation(e,tp,eg,ep,ev,re) if Duel.NegateActivation(ev) and re:GetHandler():IsRelateToEffect(re) then Duel.Destroy(eg,REASON_EFFECT) end end
